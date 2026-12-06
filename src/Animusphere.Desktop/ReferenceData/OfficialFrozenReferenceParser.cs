using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Animusphere.Cufsm.Loading;
using Animusphere.Cufsm.Section;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.ReferenceData;

/// <summary>
/// Pure, zero-I/O semantic validator and decoder for <c>official_batchcufsm5</c>.
/// Decodes strictly from the exact in-memory <see cref="FrozenReferenceByteBundle"/> whose
/// byte lengths and SHA-256 hashes were verified against <see cref="TrustedFrozenManifestCatalog"/>.
/// Never clamps indices, never interpolates, and never synthesizes fallback values.
/// </summary>
public static class OfficialFrozenReferenceParser
{
    public static OperationResult<VerifiedFrozenReferenceDataset> ValidateAndDecode(
        FrozenReferenceByteBundle bundle,
        ResultProvenanceDescriptor provenance,
        string sourceDirectoryPath,
        string resultId,
        string displayName,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(bundle);
        ArgumentNullException.ThrowIfNull(provenance);

        if (cancellationToken.IsCancellationRequested)
        {
            return CancelledResult();
        }

        if (string.IsNullOrWhiteSpace(resultId))
        {
            throw new ArgumentException("Result ID must be non-empty.", nameof(resultId));
        }

        var errors = new List<Diagnostic>();

        // 1. Parse JSON documents strictly from the verified in-memory byte arrays.
        JsonDocument? metaDoc = null;
        JsonDocument? curveDoc = null;
        JsonDocument? shapesMetaDoc = null;
        try
        {
            metaDoc = TryParseJson(bundle.MetadataJsonBytes, TrustedFrozenManifestCatalog.MetadataFileName, errors);
            curveDoc = TryParseJson(bundle.CurveJsonBytes, TrustedFrozenManifestCatalog.CurveFileName, errors);
            shapesMetaDoc = TryParseJson(bundle.ShapesMetaJsonBytes, TrustedFrozenManifestCatalog.ShapesMetaFileName, errors);

            if (errors.Count > 0 || metaDoc is null || curveDoc is null || shapesMetaDoc is null)
            {
                return OperationResult<VerifiedFrozenReferenceDataset>.Failed(Array.AsReadOnly(errors.ToArray()));
            }

            if (cancellationToken.IsCancellationRequested)
            {
                return CancelledResult();
            }

            // 2. Validate metadata.json (model, units, material, nodes, strips, solverConfig, probes).
            ParsedMetadata? parsedMeta = ValidateAndParseMetadata(metaDoc.RootElement, errors, cancellationToken);
            if (cancellationToken.IsCancellationRequested)
            {
                return CancelledResult();
            }

            // 3. Validate curve.json (caseId, lengthUnit, halfWavelengths, neigs, loadFactors).
            ParsedCurve? parsedCurve = ValidateAndParseCurve(curveDoc.RootElement, parsedMeta, errors, cancellationToken);
            if (cancellationToken.IsCancellationRequested)
            {
                return CancelledResult();
            }

            // 4. Validate shapes.meta.json (file, dataType, byteOrder, storageOrder, shape, dofOrderPerTerm, byteLength).
            ParsedShapesMeta? parsedShapesMeta = ValidateAndParseShapesMeta(shapesMetaDoc.RootElement, parsedMeta, parsedCurve, errors);

            if (errors.Count > 0 || parsedMeta is null || parsedCurve is null || parsedShapesMeta is null)
            {
                return OperationResult<VerifiedFrozenReferenceDataset>.Failed(Array.AsReadOnly(errors.ToArray()));
            }

            // 5. Validate shapes.bin exact byte length against shapes.meta.json and expected tensor size.
            long expectedBytes = checked((long)parsedShapesMeta.DofCount * parsedShapesMeta.ModeCount * parsedShapesMeta.LengthCount * sizeof(double));
            if (bundle.ShapesBinBytes.LongLength != parsedShapesMeta.ByteLength ||
                bundle.ShapesBinBytes.LongLength != expectedBytes)
            {
                errors.Add(Error(
                    ReferenceDataDiagnosticCodes.InvalidDimensions,
                    AnalysisStage.Storage,
                    $"shapes.bin byte length ({bundle.ShapesBinBytes.LongLength}) does not match shapes.meta.json byteLength ({parsedShapesMeta.ByteLength}) or tensor size ({expectedBytes}).",
                    TrustedFrozenManifestCatalog.ShapesBinFileName));
                return OperationResult<VerifiedFrozenReferenceDataset>.Failed(Array.AsReadOnly(errors.ToArray()));
            }

            // 6. Build canonical SI SectionMesh (mm) via core SectionMeshBuilder and cross-check properties & stress.
            SectionMesh? mesh = BuildAndVerifySectionMesh(parsedMeta, errors, cancellationToken);
            if (cancellationToken.IsCancellationRequested)
            {
                return CancelledResult();
            }

            if (errors.Count > 0 || mesh is null)
            {
                return OperationResult<VerifiedFrozenReferenceDataset>.Failed(Array.AsReadOnly(errors.ToArray()));
            }

            ReferenceStressResult? referenceStress = BuildAndVerifyReferenceStress(mesh, parsedMeta, errors, cancellationToken);
            if (cancellationToken.IsCancellationRequested)
            {
                return CancelledResult();
            }

            if (errors.Count > 0 || referenceStress is null)
            {
                return OperationResult<VerifiedFrozenReferenceDataset>.Failed(Array.AsReadOnly(errors.ToArray()));
            }

            // 7. Build canonical DofMap and decode all 100 x 10 x 76 eigenpairs directly from verified shapes.bin bytes.
            int[] nodeIds = mesh.Nodes.Select(n => n.Id).ToArray();
            DofMap dofMap = DofMap.Create(nodeIds, [1]);
            if (dofMap.TotalDofCount != parsedShapesMeta.DofCount)
            {
                errors.Add(Error(
                    ReferenceDataDiagnosticCodes.InvalidDofLayout,
                    AnalysisStage.ModeReconstruction,
                    $"Constructed DofMap total DOF count ({dofMap.TotalDofCount}) does not match shapes.meta.json dofCount ({parsedShapesMeta.DofCount}).",
                    TrustedFrozenManifestCatalog.ShapesMetaFileName));
                return OperationResult<VerifiedFrozenReferenceDataset>.Failed(Array.AsReadOnly(errors.ToArray()));
            }

            // Precompute per-DOF unit scale using DofMap directly so translational (U, V, W) scale by 25.4
            // and Hermite normal-slope rotation R remains dimensionless (x1.0).
            var dofScale = new double[dofMap.TotalDofCount];
            for (int d = 0; d < dofMap.TotalDofCount; d++)
            {
                DofEntry entry = dofMap.Resolve(d);
                dofScale[d] = entry.Kind == DofKind.R ? 1.0 : TrustedFrozenManifestCatalog.InchToMillimeter;
            }

            int dofCount = parsedShapesMeta.DofCount;
            int modeCount = parsedShapesMeta.ModeCount;
            int lengthCount = parsedShapesMeta.LengthCount;
            double[] halfWavelengthsMm = new double[lengthCount];
            var points = new LengthAnalysisPointResult[lengthCount];
            var classification = ModeClassificationResult.CreateUnclassified(
                ReferenceDataDiagnosticCodes.UnclassifiedReferenceNotice);
            IReadOnlyList<int> singleTerm = Array.AsReadOnly([1]);
            ReadOnlySpan<byte> shapeBytes = bundle.ShapesBinBytes;

            for (int l = 0; l < lengthCount; l++)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return CancelledResult();
                }

                double lengthMm = parsedCurve.HalfWavelengthsIn[l] * TrustedFrozenManifestCatalog.InchToMillimeter;
                if (!double.IsFinite(lengthMm) || lengthMm <= 0.0)
                {
                    errors.Add(Error(
                        ReferenceDataDiagnosticCodes.NonFiniteValue,
                        AnalysisStage.InputValidation,
                        $"Converted half-wavelength at index {l} is non-finite or non-positive.",
                        TrustedFrozenManifestCatalog.CurveFileName));
                    return OperationResult<VerifiedFrozenReferenceDataset>.Failed(Array.AsReadOnly(errors.ToArray()));
                }

                halfWavelengthsMm[l] = lengthMm;
                var modes = new BucklingMode[modeCount];

                for (int m = 0; m < modeCount; m++)
                {
                    double lambda = parsedCurve.LoadFactors[l][m];
                    var scaledVector = new double[dofCount];
                    double maxAbs = 0.0;

                    // ADR-0008 exact column-major byte offset: 8 * (d + 76 * (m + 10 * l))
                    int columnBaseElement = dofCount * (m + (modeCount * l));
                    for (int d = 0; d < dofCount; d++)
                    {
                        int byteOffset = checked((columnBaseElement + d) * sizeof(double));
                        double rawVal = BinaryPrimitives.ReadDoubleLittleEndian(shapeBytes.Slice(byteOffset, sizeof(double)));
                        if (!double.IsFinite(rawVal))
                        {
                            errors.Add(Error(
                                ReferenceDataDiagnosticCodes.NonFiniteValue,
                                AnalysisStage.ModeReconstruction,
                                $"Non-finite eigenvector entry in shapes.bin at lengthIndex={l}, mode={m + 1}, dofIndex={d} (byteOffset={byteOffset}).",
                                TrustedFrozenManifestCatalog.ShapesBinFileName));
                            return OperationResult<VerifiedFrozenReferenceDataset>.Failed(Array.AsReadOnly(errors.ToArray()));
                        }

                        double converted = rawVal * dofScale[d];
                        if (!double.IsFinite(converted))
                        {
                            errors.Add(Error(
                                ReferenceDataDiagnosticCodes.NonFiniteValue,
                                AnalysisStage.ModeReconstruction,
                                $"Unit-converted eigenvector entry overflowed at lengthIndex={l}, mode={m + 1}, dofIndex={d}.",
                                TrustedFrozenManifestCatalog.ShapesBinFileName));
                            return OperationResult<VerifiedFrozenReferenceDataset>.Failed(Array.AsReadOnly(errors.ToArray()));
                        }

                        scaledVector[d] = converted;
                        double abs = Math.Abs(converted);
                        if (abs > maxAbs)
                        {
                            maxAbs = abs;
                        }
                    }

                    if (maxAbs <= 0.0)
                    {
                        errors.Add(Error(
                            ReferenceDataDiagnosticCodes.ZeroOrInvalidEigenvector,
                            AnalysisStage.ModeReconstruction,
                            $"Eigenvector column at lengthIndex={l}, mode={m + 1} is identically zero; synthetic substitution is forbidden.",
                            TrustedFrozenManifestCatalog.ShapesBinFileName));
                        return OperationResult<VerifiedFrozenReferenceDataset>.Failed(Array.AsReadOnly(errors.ToArray()));
                    }

                    double criticalAxialForceN = lambda * referenceStress.ReferenceAxialForceN;
                    if (!double.IsFinite(criticalAxialForceN))
                    {
                        errors.Add(Error(
                            ReferenceDataDiagnosticCodes.NonFiniteValue,
                            AnalysisStage.ModeReconstruction,
                            $"Computed critical axial force overflowed at lengthIndex={l}, mode={m + 1}.",
                            TrustedFrozenManifestCatalog.CurveFileName));
                        return OperationResult<VerifiedFrozenReferenceDataset>.Failed(Array.AsReadOnly(errors.ToArray()));
                    }

                    modes[m] = new BucklingMode(
                        modeIndex: m + 1,
                        loadFactorLambda: lambda,
                        criticalAxialForceN: criticalAxialForceN,
                        criticalMomentXMxNmm: 0.0,
                        criticalMomentZMzNmm: 0.0,
                        rawEigenvector: scaledVector,
                        dofMap: dofMap,
                        normalizationRule: ModeNormalizationRule.Custom,
                        preNormalizationScale: maxAbs,
                        normalizedResidual: 0.0,
                        clusterId: 0,
                        classification: classification);
                }

                points[l] = new LengthAnalysisPointResult(
                    LengthKind: LengthParameterKind.HalfWavelength,
                    LengthMm: lengthMm,
                    EndCondition: EndConditionKind.SimplySupported,
                    LongitudinalTerms: singleTerm,
                    Modes: Array.AsReadOnly(modes),
                    RequestedModeCount: modeCount,
                    ValidPositiveRootCount: modeCount,
                    MissingRootCount: 0,
                    Diagnostics: []);
            }

            // 8. Build read-only RunManifest, AnalysisResult, and WorkspaceResultDescriptor.
            // Crucially:
            //   - BoundInputHash is NULL so this read-only reference NEVER attaches to the user's editable model.
            //   - AlgorithmBenchmarkStatus / EngineeringAcceptanceStatus stay NotRun (never self-claim Passed).
            //   - IsEligibleForDesignCodeInput is permanently false.
            var runManifest = new RunManifest(
                SchemaVersion: ContractMetadata.ContractSchemaVersion,
                InputHash: provenance.ResultDigestSha256,
                MeshHash: mesh.ContentHash ?? string.Empty,
                CoreVersion: "0.2.0-alpha.2",
                CoreCommit: "read-only-frozen-reference",
                PinnedUpstreamCommit: TrustedFrozenManifestCatalog.PinnedUpstreamCommit,
                MethodVersion: "CUFSM-5.70-official_batchcufsm5-frozen-import",
                ToleranceVersion: TrustedFrozenManifestCatalog.ToleranceVersion,
                RuntimePlatform: RuntimeInformation.OSDescription,
                ProcessArchitecture: RuntimeInformation.ProcessArchitecture.ToString(),
                SolverBackendName: "FrozenMatlabReferenceImport (Non-Autonomous, Read-Only)",
                SolverBackendVersion: "MATLAB 26.2.0.3386108 (R2026b) frozen archive",
                ThreadCount: 1,
                EvidenceId: TrustedFrozenManifestCatalog.OfficialManifestSourceId,
                ApplicableScope: "Read-only official_batchcufsm5 frozen MATLAB reference (19 nodes, 18 strips, S-S, m=[1], 100 half-wavelengths x 10 modes, 76 DOF/col). Non-autonomous; not eligible for design-code input.",
                DesignCodeStandardVersion: null,
                DesignCodeStandardApplicability: ContractMetadata.DesignCodeStandardNotApplicable);

            var analysisResult = new AnalysisResult(
                CaseId: TrustedFrozenManifestCatalog.OfficialDatasetId,
                CaseOrigin: CaseOriginKind.Official,
                AnalysisType: AnalysisType.SignatureCurve,
                ExecutionStatus: ExecutionStatus.Completed,
                ConvergenceStatus: ConvergenceStatus.NotEvaluated,
                AlgorithmBenchmarkStatus: VerificationStatus.NotRun,
                EngineeringAcceptanceStatus: VerificationStatus.NotRun,
                Manifest: runManifest,
                ReferenceStress: referenceStress,
                Points: Array.AsReadOnly(points),
                Diagnostics: []);

            var descriptor = new WorkspaceResultDescriptor(
                resultId: resultId,
                provenance: provenance,
                boundProjectVersion: 0,
                stalenessState: ResultStalenessState.Current,
                summaryClassificationStatus: ModeClassificationStatus.Unclassified,
                classificationNotice: ReferenceDataDiagnosticCodes.UnclassifiedReferenceNotice,
                isEligibleForDesignCodeInput: false,
                boundInputHash: null,
                boundMeshHash: mesh.ContentHash,
                resultSectionMesh: mesh,
                analysisResult: analysisResult,
                lengthCount: lengthCount,
                modeCountPerLength: modeCount);

            FrozenReferenceFileDigest[] fileDigests = bundle.ComputeFileDigests();

            var verified = new VerifiedFrozenReferenceDataset(
                ResultId: resultId,
                DisplayName: displayName,
                SourceDirectoryPath: sourceDirectoryPath,
                Provenance: provenance,
                SectionMesh: mesh,
                DofMap: dofMap,
                Material: parsedMeta.Material,
                ReferenceStress: referenceStress,
                AnalysisResult: analysisResult,
                ResultDescriptor: descriptor,
                FileDigests: Array.AsReadOnly(fileDigests),
                ProbeSummaries: Array.AsReadOnly(parsedMeta.Probes),
                HalfWavelengthsIn: Array.AsReadOnly(parsedCurve.HalfWavelengthsIn),
                HalfWavelengthsMm: Array.AsReadOnly(halfWavelengthsMm),
                DofCount: dofCount,
                ModeCount: modeCount,
                LengthCount: lengthCount,
                LocalMinLengthIndex1Based: parsedMeta.LocalMinIndex1Based,
                LocalMinHalfWavelengthMm: parsedMeta.LocalMinHalfWavelengthIn * TrustedFrozenManifestCatalog.InchToMillimeter,
                LocalMinLambda: parsedMeta.LocalMinLf,
                DistortionalMinLengthIndex1Based: parsedMeta.DistMinIndex1Based,
                DistortionalMinHalfWavelengthMm: parsedMeta.DistMinHalfWavelengthIn * TrustedFrozenManifestCatalog.InchToMillimeter,
                DistortionalMinLambda: parsedMeta.DistMinLf);

            return OperationResult<VerifiedFrozenReferenceDataset>.Succeeded(verified);
        }
        finally
        {
            metaDoc?.Dispose();
            curveDoc?.Dispose();
            shapesMetaDoc?.Dispose();
        }
    }

    private sealed record ParsedNodeRow(
        int Id,
        double XIn,
        double ZIn,
        NodeDofFlags DofFlags,
        double StressKsi);

    private sealed record ParsedStripRow(
        int Id,
        int StartNodeId,
        int EndNodeId,
        double ThicknessIn,
        int MaterialId);

    private sealed record ParsedMetadata(
        string LengthUnit,
        string ForceUnit,
        string StressUnit,
        string MomentUnit,
        FrozenReferenceMaterialSummary Material,
        ParsedNodeRow[] Nodes,
        ParsedStripRow[] Strips,
        int LengthCount,
        int ModeCount,
        int DofCount,
        double LengthMinIn,
        double LengthMaxIn,
        double ExpectedAreaIn2,
        double ExpectedYieldAxialForceKip,
        int LocalMinIndex1Based,
        double LocalMinHalfWavelengthIn,
        double LocalMinLf,
        int DistMinIndex1Based,
        double DistMinHalfWavelengthIn,
        double DistMinLf,
        FrozenReferenceProbeSummary[] Probes);

    private sealed record ParsedCurve(
        string LengthUnit,
        int ModeCount,
        double[] HalfWavelengthsIn,
        double[][] LoadFactors);

    private sealed record ParsedShapesMeta(
        int DofCount,
        int ModeCount,
        int LengthCount,
        long ByteLength);

    private static JsonDocument? TryParseJson(byte[] bytes, string fileName, List<Diagnostic> errors)
    {
        try
        {
            return JsonDocument.Parse(bytes, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow
            });
        }
        catch (JsonException ex)
        {
            errors.Add(Error(
                ReferenceDataDiagnosticCodes.InvalidJson,
                AnalysisStage.Storage,
                $"File '{fileName}' is not valid strict JSON ({ex.Message}).",
                fileName));
            return null;
        }
    }

    private static ParsedMetadata? ValidateAndParseMetadata(
        JsonElement root,
        List<Diagnostic> errors,
        CancellationToken cancellationToken)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            errors.Add(Error(
                ReferenceDataDiagnosticCodes.InvalidModelMetadata,
                AnalysisStage.InputValidation,
                "metadata.json root must be a JSON object.",
                TrustedFrozenManifestCatalog.MetadataFileName));
            return null;
        }

        string? caseId = TryGetString(root, "caseId");
        string? caseKind = TryGetString(root, "caseKind");
        if (!string.Equals(caseId, TrustedFrozenManifestCatalog.OfficialDatasetId, StringComparison.Ordinal) ||
            !string.Equals(caseKind, "Official", StringComparison.Ordinal))
        {
            errors.Add(Error(
                ReferenceDataDiagnosticCodes.InvalidModelMetadata,
                AnalysisStage.InputValidation,
                $"metadata.json caseId/caseKind mismatch (got '{caseId}' / '{caseKind}'; expected '{TrustedFrozenManifestCatalog.OfficialDatasetId}' / 'Official').",
                TrustedFrozenManifestCatalog.MetadataFileName));
        }

        // Units validation: strictly kip/in/ksi/kip*in for official_batchcufsm5
        string lengthUnit = string.Empty;
        string forceUnit = string.Empty;
        string stressUnit = string.Empty;
        string momentUnit = string.Empty;
        if (!root.TryGetProperty("units", out JsonElement unitsElem) || unitsElem.ValueKind != JsonValueKind.Object)
        {
            errors.Add(Error(
                ReferenceDataDiagnosticCodes.InvalidUnits,
                AnalysisStage.InputValidation,
                "metadata.json is missing required 'units' object.",
                TrustedFrozenManifestCatalog.MetadataFileName));
        }
        else
        {
            lengthUnit = TryGetString(unitsElem, "length") ?? string.Empty;
            forceUnit = TryGetString(unitsElem, "force") ?? string.Empty;
            stressUnit = TryGetString(unitsElem, "stress") ?? string.Empty;
            momentUnit = TryGetString(unitsElem, "moment") ?? string.Empty;

            if (!string.Equals(lengthUnit, "in", StringComparison.Ordinal) ||
                !string.Equals(forceUnit, "kip", StringComparison.Ordinal) ||
                !string.Equals(stressUnit, "ksi", StringComparison.Ordinal) ||
                !string.Equals(momentUnit, "kip*in", StringComparison.Ordinal))
            {
                errors.Add(Error(
                    ReferenceDataDiagnosticCodes.InvalidUnits,
                    AnalysisStage.InputValidation,
                    $"metadata.json units mismatch (got length='{lengthUnit}', force='{forceUnit}', stress='{stressUnit}', moment='{momentUnit}'; expected 'in', 'kip', 'ksi', 'kip*in').",
                    TrustedFrozenManifestCatalog.MetadataFileName));
            }
        }

        // Material validation: prop = [100, 29500, 29500, 0.3, 0.3, 11346.15]
        FrozenReferenceMaterialSummary? materialSummary = ValidateAndParseMaterial(root, errors);

        // Nodes validation: nodeBeforeStripmain (19 x 8)
        ParsedNodeRow[]? nodes = ValidateAndParseNodes(root, errors);

        // Strips validation: elemAfterDoubler (18 x 5)
        ParsedStripRow[]? strips = ValidateAndParseStrips(root, materialSummary?.UpstreamMaterialId ?? TrustedFrozenManifestCatalog.ExpectedUpstreamMaterialId, errors);

        // Pre-stripmain stress assertion
        if (!root.TryGetProperty("preStripmainStressAssertion", out JsonElement stressAssert) ||
            stressAssert.ValueKind != JsonValueKind.Object ||
            !TryGetBool(stressAssert, "passed", out bool stressAssertPassed) ||
            !stressAssertPassed)
        {
            errors.Add(Error(
                ReferenceDataDiagnosticCodes.InvalidModelMetadata,
                AnalysisStage.ReferenceStress,
                "metadata.json preStripmainStressAssertion is missing or did not pass.",
                TrustedFrozenManifestCatalog.MetadataFileName));
        }

        // Solver config validation
        int nlengths = 0;
        int neigs = 0;
        int dofCount = 0;
        double lengthMinIn = 0.0;
        double lengthMaxIn = 0.0;
        int localMinIdx = 29;
        double localMinA = 0.0;
        double localMinLf = 0.0;
        int distMinIdx = 55;
        double distMinA = 0.0;
        double distMinLf = 0.0;

        if (!root.TryGetProperty("solverConfig", out JsonElement sc) || sc.ValueKind != JsonValueKind.Object)
        {
            errors.Add(Error(
                ReferenceDataDiagnosticCodes.InvalidModelMetadata,
                AnalysisStage.InputValidation,
                "metadata.json is missing required 'solverConfig' object.",
                TrustedFrozenManifestCatalog.MetadataFileName));
        }
        else
        {
            string? bc = TryGetString(sc, "BC");
            if (!string.Equals(bc, "S-S", StringComparison.Ordinal))
            {
                errors.Add(Error(
                    ReferenceDataDiagnosticCodes.InvalidModelMetadata,
                    AnalysisStage.InputValidation,
                    $"metadata.json solverConfig.BC must be 'S-S' for official_batchcufsm5 (got '{bc}').",
                    TrustedFrozenManifestCatalog.MetadataFileName));
            }

            if (!TryGetExactInt32(sc, "nlengths", out nlengths) || nlengths != TrustedFrozenManifestCatalog.ExpectedLengthCount)
            {
                errors.Add(Error(
                    ReferenceDataDiagnosticCodes.InvalidDimensions,
                    AnalysisStage.InputValidation,
                    $"metadata.json solverConfig.nlengths must be {TrustedFrozenManifestCatalog.ExpectedLengthCount} (got {nlengths}).",
                    TrustedFrozenManifestCatalog.MetadataFileName));
            }

            if (!TryGetExactInt32(sc, "neigs", out neigs) || neigs != TrustedFrozenManifestCatalog.ExpectedModeCount)
            {
                errors.Add(Error(
                    ReferenceDataDiagnosticCodes.InvalidDimensions,
                    AnalysisStage.InputValidation,
                    $"metadata.json solverConfig.neigs must be {TrustedFrozenManifestCatalog.ExpectedModeCount} (got {neigs}).",
                    TrustedFrozenManifestCatalog.MetadataFileName));
            }

            if (!TryGetExactInt32(sc, "dofCount", out dofCount) || dofCount != TrustedFrozenManifestCatalog.ExpectedDofCount)
            {
                errors.Add(Error(
                    ReferenceDataDiagnosticCodes.InvalidDimensions,
                    AnalysisStage.InputValidation,
                    $"metadata.json solverConfig.dofCount must be {TrustedFrozenManifestCatalog.ExpectedDofCount} (got {dofCount}).",
                    TrustedFrozenManifestCatalog.MetadataFileName));
            }

            if (!TryGetExactInt32(sc, "m_a", out int ma) || ma != 1)
            {
                errors.Add(Error(
                    ReferenceDataDiagnosticCodes.InvalidModelMetadata,
                    AnalysisStage.InputValidation,
                    $"metadata.json solverConfig.m_a must be 1 for signature curve half-wavelength reference (got {ma}).",
                    TrustedFrozenManifestCatalog.MetadataFileName));
            }

            if (!TryGetExactInt32(sc, "cFSMAnalysis", out int cfsm) || cfsm != 0)
            {
                errors.Add(Error(
                    ReferenceDataDiagnosticCodes.InvalidModelMetadata,
                    AnalysisStage.ModeClassification,
                    $"metadata.json solverConfig.cFSMAnalysis must be 0 (unclassified) for official_batchcufsm5 (got {cfsm}).",
                    TrustedFrozenManifestCatalog.MetadataFileName));
            }

            if (!TryGetFiniteDouble(sc, "lengthMin", out lengthMinIn) || lengthMinIn <= 0.0 ||
                !TryGetFiniteDouble(sc, "lengthMax", out lengthMaxIn) || lengthMaxIn <= lengthMinIn)
            {
                errors.Add(Error(
                    ReferenceDataDiagnosticCodes.InvalidDimensions,
                    AnalysisStage.InputValidation,
                    "metadata.json solverConfig.lengthMin/lengthMax must be positive finite values with lengthMin < lengthMax.",
                    TrustedFrozenManifestCatalog.MetadataFileName));
            }

            _ = TryGetExactInt32(sc, "localMinIndex1Based", out localMinIdx);
            _ = TryGetFiniteDouble(sc, "localMinHalfWavelength", out localMinA);
            _ = TryGetFiniteDouble(sc, "localMinLF", out localMinLf);
            _ = TryGetExactInt32(sc, "distMinIndex1Based", out distMinIdx);
            _ = TryGetFiniteDouble(sc, "distMinHalfWavelength", out distMinA);
            _ = TryGetFiniteDouble(sc, "distMinLF", out distMinLf);
        }

        // Section properties & yieldMPOutputs cross-check values
        double expectedAreaIn2 = 0.0;
        if (!root.TryGetProperty("sectionProperties", out JsonElement secProp) ||
            secProp.ValueKind != JsonValueKind.Object ||
            !TryGetFiniteDouble(secProp, "A", out expectedAreaIn2) || expectedAreaIn2 <= 0.0)
        {
            errors.Add(Error(
                ReferenceDataDiagnosticCodes.InvalidModelMetadata,
                AnalysisStage.SectionProperties,
                "metadata.json sectionProperties.A is missing or invalid.",
                TrustedFrozenManifestCatalog.MetadataFileName));
        }

        double expectedYieldP = 0.0;
        if (!root.TryGetProperty("yieldMPOutputs", out JsonElement yieldOut) ||
            yieldOut.ValueKind != JsonValueKind.Object ||
            !TryGetFiniteDouble(yieldOut, "P", out expectedYieldP) || expectedYieldP <= 0.0)
        {
            errors.Add(Error(
                ReferenceDataDiagnosticCodes.InvalidModelMetadata,
                AnalysisStage.ReferenceStress,
                "metadata.json yieldMPOutputs.P is missing or invalid.",
                TrustedFrozenManifestCatalog.MetadataFileName));
        }

        // Parse probe summaries if present
        var probes = new List<FrozenReferenceProbeSummary>();
        if (root.TryGetProperty("probes", out JsonElement probesElem) && probesElem.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement p in probesElem.EnumerateArray())
            {
                if (p.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                string? probeDir = TryGetString(p, "probeDir");
                if (!string.IsNullOrWhiteSpace(probeDir) &&
                    TryGetExactInt32(p, "lengthIndex1Based", out int idx1) &&
                    TryGetFiniteDouble(p, "halfWavelength", out double hwIn) && hwIn > 0.0 &&
                    TryGetFiniteDouble(p, "mode1LoadFactor", out double lf1) && lf1 > 0.0)
                {
                    probes.Add(new FrozenReferenceProbeSummary(
                        probeDir,
                        idx1,
                        hwIn,
                        hwIn * TrustedFrozenManifestCatalog.InchToMillimeter,
                        lf1));
                }
            }
        }

        if (cancellationToken.IsCancellationRequested ||
            errors.Count > 0 ||
            materialSummary is null ||
            nodes is null ||
            strips is null)
        {
            return null;
        }

        return new ParsedMetadata(
            LengthUnit: lengthUnit,
            ForceUnit: forceUnit,
            StressUnit: stressUnit,
            MomentUnit: momentUnit,
            Material: materialSummary,
            Nodes: nodes,
            Strips: strips,
            LengthCount: nlengths,
            ModeCount: neigs,
            DofCount: dofCount,
            LengthMinIn: lengthMinIn,
            LengthMaxIn: lengthMaxIn,
            ExpectedAreaIn2: expectedAreaIn2,
            ExpectedYieldAxialForceKip: expectedYieldP,
            LocalMinIndex1Based: localMinIdx,
            LocalMinHalfWavelengthIn: localMinA,
            LocalMinLf: localMinLf,
            DistMinIndex1Based: distMinIdx,
            DistMinHalfWavelengthIn: distMinA,
            DistMinLf: distMinLf,
            Probes: probes.ToArray());
    }

    private static FrozenReferenceMaterialSummary? ValidateAndParseMaterial(JsonElement root, List<Diagnostic> errors)
    {
        if (!root.TryGetProperty("prop", out JsonElement propElem) || propElem.ValueKind != JsonValueKind.Array)
        {
            errors.Add(Error(
                ReferenceDataDiagnosticCodes.InvalidMaterial,
                AnalysisStage.InputValidation,
                "metadata.json is missing required 'prop' material array.",
                TrustedFrozenManifestCatalog.MetadataFileName));
            return null;
        }

        if (propElem.GetArrayLength() != 6)
        {
            errors.Add(Error(
                ReferenceDataDiagnosticCodes.InvalidMaterial,
                AnalysisStage.InputValidation,
                $"metadata.json 'prop' array must have exactly 6 elements [id, Ex, Ey, nuX, nuY, G] (got {propElem.GetArrayLength()}).",
                TrustedFrozenManifestCatalog.MetadataFileName));
            return null;
        }

        var vals = new double[6];
        for (int i = 0; i < 6; i++)
        {
            if (!TryGetFiniteDouble(propElem[i], out double v))
            {
                errors.Add(Error(
                    ReferenceDataDiagnosticCodes.NonFiniteValue,
                    AnalysisStage.InputValidation,
                    $"metadata.json prop[{i}] is not a finite number.",
                    TrustedFrozenManifestCatalog.MetadataFileName));
                return null;
            }

            vals[i] = v;
        }

        int matId = (int)Math.Round(vals[0]);
        if (Math.Abs(vals[0] - matId) > 1e-12 || matId != TrustedFrozenManifestCatalog.ExpectedUpstreamMaterialId)
        {
            errors.Add(Error(
                ReferenceDataDiagnosticCodes.InvalidMaterial,
                AnalysisStage.InputValidation,
                $"metadata.json material ID must be {TrustedFrozenManifestCatalog.ExpectedUpstreamMaterialId} (got {vals[0].ToString("G17", CultureInfo.InvariantCulture)}).",
                TrustedFrozenManifestCatalog.MetadataFileName));
            return null;
        }

        double exKsi = vals[1];
        double eyKsi = vals[2];
        double nuX = vals[3];
        double nuY = vals[4];
        double gKsi = vals[5];

        if (exKsi <= 0.0 || eyKsi <= 0.0 || gKsi <= 0.0 ||
            nuX <= -1.0 || nuX >= 0.5 ||
            nuY <= -1.0 || nuY >= 0.5)
        {
            errors.Add(Error(
                ReferenceDataDiagnosticCodes.InvalidMaterial,
                AnalysisStage.InputValidation,
                $"metadata.json material constants out of physical elastic bounds (Ex={exKsi}, Ey={eyKsi}, nuX={nuX}, nuY={nuY}, G={gKsi}).",
                TrustedFrozenManifestCatalog.MetadataFileName));
            return null;
        }

        if (Math.Abs(exKsi - TrustedFrozenManifestCatalog.ExpectedUpstreamExKsi) > 1e-9 ||
            Math.Abs(eyKsi - TrustedFrozenManifestCatalog.ExpectedUpstreamEyKsi) > 1e-9 ||
            Math.Abs(nuX - TrustedFrozenManifestCatalog.ExpectedUpstreamNuX) > 1e-12 ||
            Math.Abs(nuY - TrustedFrozenManifestCatalog.ExpectedUpstreamNuY) > 1e-12 ||
            Math.Abs(gKsi - TrustedFrozenManifestCatalog.ExpectedUpstreamRoundedGKsi) > 1e-9)
        {
            errors.Add(Error(
                ReferenceDataDiagnosticCodes.InvalidMaterial,
                AnalysisStage.InputValidation,
                $"metadata.json material constants do not match official_batchcufsm5 [Ex=Ey=29500 ksi, nu=0.3, G=11346.15 ksi] (got Ex={exKsi}, Ey={eyKsi}, nuX={nuX}, nuY={nuY}, G={gKsi}).",
                TrustedFrozenManifestCatalog.MetadataFileName));
            return null;
        }

        // Convert to canonical MPa preserving the exact upstream rounded shear modulus G without silent rewriting.
        double exMpa = exKsi * TrustedFrozenManifestCatalog.KsiToMegapascal;
        double eyMpa = eyKsi * TrustedFrozenManifestCatalog.KsiToMegapascal;
        double gMpa = gKsi * TrustedFrozenManifestCatalog.KsiToMegapascal;

        MaterialDefinition canonicalMaterial = MaterialDefinition.CreateUpstreamPreserved(
            id: $"MAT-OFFICIAL-{matId}",
            name: "Official CUFSM5 Steel (Converted from ksi to MPa)",
            model: MaterialModel.IsotropicLinearElastic,
            ex: exMpa,
            ey: eyMpa,
            nuX: nuX,
            nuY: nuY,
            shearModulus: gMpa,
            source: $"official_batchcufsm5 upstream prop[100] (Ex=Ey=29500 ksi, nu=0.3, G=11346.15 ksi) * {TrustedFrozenManifestCatalog.KsiToMegapascal:G17} MPa/ksi",
            unitSystem: UnitSystemId.CanonicalMillimeterNewtonMpa,
            notes: "Preserves exact upstream rounded shear modulus G = 11346.15 ksi converted to MPa without recalculating E/(2*(1+nu)).");

        return new FrozenReferenceMaterialSummary(matId, exKsi, eyKsi, nuX, nuY, gKsi, canonicalMaterial);
    }

    private static ParsedNodeRow[]? ValidateAndParseNodes(JsonElement root, List<Diagnostic> errors)
    {
        if (!root.TryGetProperty("nodeBeforeStripmain", out JsonElement nodesElem) || nodesElem.ValueKind != JsonValueKind.Array)
        {
            errors.Add(Error(
                ReferenceDataDiagnosticCodes.InvalidModelMetadata,
                AnalysisStage.Geometry,
                "metadata.json is missing required 'nodeBeforeStripmain' array.",
                TrustedFrozenManifestCatalog.MetadataFileName));
            return null;
        }

        int count = nodesElem.GetArrayLength();
        if (count != TrustedFrozenManifestCatalog.ExpectedNodeCount)
        {
            errors.Add(Error(
                ReferenceDataDiagnosticCodes.InvalidDimensions,
                AnalysisStage.Geometry,
                $"metadata.json nodeBeforeStripmain must contain exactly {TrustedFrozenManifestCatalog.ExpectedNodeCount} nodes (got {count}).",
                TrustedFrozenManifestCatalog.MetadataFileName));
            return null;
        }

        var rows = new ParsedNodeRow[count];
        for (int i = 0; i < count; i++)
        {
            JsonElement row = nodesElem[i];
            if (row.ValueKind != JsonValueKind.Array || row.GetArrayLength() != 8)
            {
                errors.Add(Error(
                    ReferenceDataDiagnosticCodes.InvalidModelMetadata,
                    AnalysisStage.Geometry,
                    $"metadata.json nodeBeforeStripmain[{i}] must be an 8-element numeric array.",
                    TrustedFrozenManifestCatalog.MetadataFileName));
                return null;
            }

            if (!TryGetExactInt32(row[0], out int nodeId) ||
                !TryGetFiniteDouble(row[1], out double xIn) ||
                !TryGetFiniteDouble(row[2], out double zIn) ||
                !TryGetExactInt32(row[3], out int fU) ||
                !TryGetExactInt32(row[4], out int fV) ||
                !TryGetExactInt32(row[5], out int fW) ||
                !TryGetExactInt32(row[6], out int fR) ||
                !TryGetFiniteDouble(row[7], out double stressKsi))
            {
                errors.Add(Error(
                    ReferenceDataDiagnosticCodes.NonFiniteValue,
                    AnalysisStage.Geometry,
                    $"metadata.json nodeBeforeStripmain[{i}] contains invalid or non-finite values.",
                    TrustedFrozenManifestCatalog.MetadataFileName));
                return null;
            }

            if (nodeId != i + 1)
            {
                errors.Add(Error(
                    ReferenceDataDiagnosticCodes.InvalidDofLayout,
                    AnalysisStage.Geometry,
                    $"metadata.json nodeBeforeStripmain[{i}] expected node ID {i + 1} for deterministic 76-DOF mapping (got {nodeId}).",
                    TrustedFrozenManifestCatalog.MetadataFileName));
                return null;
            }

            if (fU is not (0 or 1) || fV is not (0 or 1) || fW is not (0 or 1) || fR is not (0 or 1))
            {
                errors.Add(Error(
                    ReferenceDataDiagnosticCodes.InvalidModelMetadata,
                    AnalysisStage.Geometry,
                    $"metadata.json nodeBeforeStripmain[{i}] DOF flags must be 0 or 1.",
                    TrustedFrozenManifestCatalog.MetadataFileName));
                return null;
            }

            if (Math.Abs(stressKsi - TrustedFrozenManifestCatalog.ExpectedUniformStressKsi) > 1e-9)
            {
                errors.Add(Error(
                    ReferenceDataDiagnosticCodes.InvalidModelMetadata,
                    AnalysisStage.ReferenceStress,
                    $"metadata.json nodeBeforeStripmain[{i}] stress must equal uniform +50 ksi (got {stressKsi}).",
                    TrustedFrozenManifestCatalog.MetadataFileName));
                return null;
            }

            rows[i] = new ParsedNodeRow(nodeId, xIn, zIn, new NodeDofFlags(fU == 1, fV == 1, fW == 1, fR == 1), stressKsi);
        }

        return rows;
    }

    private static ParsedStripRow[]? ValidateAndParseStrips(JsonElement root, int expectedMaterialId, List<Diagnostic> errors)
    {
        if (!root.TryGetProperty("elemAfterDoubler", out JsonElement elemsElem) || elemsElem.ValueKind != JsonValueKind.Array)
        {
            errors.Add(Error(
                ReferenceDataDiagnosticCodes.InvalidModelMetadata,
                AnalysisStage.Geometry,
                "metadata.json is missing required 'elemAfterDoubler' array.",
                TrustedFrozenManifestCatalog.MetadataFileName));
            return null;
        }

        int count = elemsElem.GetArrayLength();
        if (count != TrustedFrozenManifestCatalog.ExpectedStripCount)
        {
            errors.Add(Error(
                ReferenceDataDiagnosticCodes.InvalidDimensions,
                AnalysisStage.Geometry,
                $"metadata.json elemAfterDoubler must contain exactly {TrustedFrozenManifestCatalog.ExpectedStripCount} strips (got {count}).",
                TrustedFrozenManifestCatalog.MetadataFileName));
            return null;
        }

        var rows = new ParsedStripRow[count];
        for (int i = 0; i < count; i++)
        {
            JsonElement row = elemsElem[i];
            if (row.ValueKind != JsonValueKind.Array || row.GetArrayLength() != 5)
            {
                errors.Add(Error(
                    ReferenceDataDiagnosticCodes.InvalidModelMetadata,
                    AnalysisStage.Geometry,
                    $"metadata.json elemAfterDoubler[{i}] must be a 5-element numeric array.",
                    TrustedFrozenManifestCatalog.MetadataFileName));
                return null;
            }

            if (!TryGetExactInt32(row[0], out int stripId) ||
                !TryGetExactInt32(row[1], out int n1) ||
                !TryGetExactInt32(row[2], out int n2) ||
                !TryGetFiniteDouble(row[3], out double tIn) ||
                !TryGetExactInt32(row[4], out int matId))
            {
                errors.Add(Error(
                    ReferenceDataDiagnosticCodes.NonFiniteValue,
                    AnalysisStage.Geometry,
                    $"metadata.json elemAfterDoubler[{i}] contains invalid or non-finite values.",
                    TrustedFrozenManifestCatalog.MetadataFileName));
                return null;
            }

            if (tIn <= 0.0)
            {
                errors.Add(Error(
                    ReferenceDataDiagnosticCodes.InvalidModelMetadata,
                    AnalysisStage.Geometry,
                    $"metadata.json elemAfterDoubler[{i}] thickness must be strictly positive (got {tIn}).",
                    TrustedFrozenManifestCatalog.MetadataFileName));
                return null;
            }

            if (matId != expectedMaterialId)
            {
                errors.Add(Error(
                    ReferenceDataDiagnosticCodes.InvalidMaterial,
                    AnalysisStage.Geometry,
                    $"metadata.json elemAfterDoubler[{i}] references material ID {matId}, expected {expectedMaterialId}.",
                    TrustedFrozenManifestCatalog.MetadataFileName));
                return null;
            }

            rows[i] = new ParsedStripRow(stripId, n1, n2, tIn, matId);
        }

        return rows;
    }

    private static ParsedCurve? ValidateAndParseCurve(
        JsonElement root,
        ParsedMetadata? meta,
        List<Diagnostic> errors,
        CancellationToken cancellationToken)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            errors.Add(Error(
                ReferenceDataDiagnosticCodes.InvalidModelMetadata,
                AnalysisStage.InputValidation,
                "curve.json root must be a JSON object.",
                TrustedFrozenManifestCatalog.CurveFileName));
            return null;
        }

        string? caseId = TryGetString(root, "caseId");
        string? caseKind = TryGetString(root, "caseKind");
        if (!string.Equals(caseId, TrustedFrozenManifestCatalog.OfficialDatasetId, StringComparison.Ordinal) ||
            !string.Equals(caseKind, "Official", StringComparison.Ordinal))
        {
            errors.Add(Error(
                ReferenceDataDiagnosticCodes.InvalidModelMetadata,
                AnalysisStage.InputValidation,
                $"curve.json caseId/caseKind mismatch (got '{caseId}' / '{caseKind}').",
                TrustedFrozenManifestCatalog.CurveFileName));
        }

        string? lengthUnit = TryGetString(root, "lengthUnit");
        if (!string.Equals(lengthUnit, "in", StringComparison.Ordinal) ||
            (meta is not null && !string.Equals(lengthUnit, meta.LengthUnit, StringComparison.Ordinal)))
        {
            errors.Add(Error(
                ReferenceDataDiagnosticCodes.InvalidUnits,
                AnalysisStage.InputValidation,
                $"curve.json lengthUnit '{lengthUnit}' is invalid or inconsistent with metadata.json length unit '{meta?.LengthUnit ?? "in"}'.",
                TrustedFrozenManifestCatalog.CurveFileName));
        }

        if (!TryGetExactInt32(root, "neigs", out int neigs) || neigs != TrustedFrozenManifestCatalog.ExpectedModeCount)
        {
            errors.Add(Error(
                ReferenceDataDiagnosticCodes.InvalidDimensions,
                AnalysisStage.InputValidation,
                $"curve.json neigs must equal {TrustedFrozenManifestCatalog.ExpectedModeCount} (got {neigs}).",
                TrustedFrozenManifestCatalog.CurveFileName));
        }

        if (!root.TryGetProperty("halfWavelengths", out JsonElement hwElem) || hwElem.ValueKind != JsonValueKind.Array)
        {
            errors.Add(Error(
                ReferenceDataDiagnosticCodes.InvalidDimensions,
                AnalysisStage.InputValidation,
                "curve.json is missing required 'halfWavelengths' array.",
                TrustedFrozenManifestCatalog.CurveFileName));
            return null;
        }

        int hwCount = hwElem.GetArrayLength();
        if (hwCount != TrustedFrozenManifestCatalog.ExpectedLengthCount)
        {
            errors.Add(Error(
                ReferenceDataDiagnosticCodes.InvalidDimensions,
                AnalysisStage.InputValidation,
                $"curve.json halfWavelengths length must be {TrustedFrozenManifestCatalog.ExpectedLengthCount} (got {hwCount}).",
                TrustedFrozenManifestCatalog.CurveFileName));
            return null;
        }

        var halfWavelengths = new double[hwCount];
        for (int l = 0; l < hwCount; l++)
        {
            if (!TryGetFiniteDouble(hwElem[l], out double aIn) || aIn <= 0.0)
            {
                errors.Add(Error(
                    ReferenceDataDiagnosticCodes.NonFiniteValue,
                    AnalysisStage.InputValidation,
                    $"curve.json halfWavelengths[{l}] must be strictly positive and finite.",
                    TrustedFrozenManifestCatalog.CurveFileName));
                return null;
            }

            if (l > 0 && aIn <= halfWavelengths[l - 1])
            {
                errors.Add(Error(
                    ReferenceDataDiagnosticCodes.InvalidDimensions,
                    AnalysisStage.InputValidation,
                    $"curve.json halfWavelengths must be strictly ascending (index {l}: {aIn} <= {halfWavelengths[l - 1]}).",
                    TrustedFrozenManifestCatalog.CurveFileName));
                return null;
            }

            halfWavelengths[l] = aIn;
        }

        if (meta is not null &&
            (Math.Abs(halfWavelengths[0] - meta.LengthMinIn) > 1e-12 ||
             Math.Abs(halfWavelengths[^1] - meta.LengthMaxIn) > 1e-12))
        {
            errors.Add(Error(
                ReferenceDataDiagnosticCodes.InvalidDimensions,
                AnalysisStage.InputValidation,
                $"curve.json half-wavelength endpoints [{halfWavelengths[0]}, {halfWavelengths[^1]}] do not match metadata.json solverConfig [{meta.LengthMinIn}, {meta.LengthMaxIn}].",
                TrustedFrozenManifestCatalog.CurveFileName));
        }

        if (!root.TryGetProperty("loadFactors", out JsonElement lfElem) || lfElem.ValueKind != JsonValueKind.Array)
        {
            errors.Add(Error(
                ReferenceDataDiagnosticCodes.InvalidDimensions,
                AnalysisStage.InputValidation,
                "curve.json is missing required 'loadFactors' matrix.",
                TrustedFrozenManifestCatalog.CurveFileName));
            return null;
        }

        if (lfElem.GetArrayLength() != hwCount)
        {
            errors.Add(Error(
                ReferenceDataDiagnosticCodes.InvalidDimensions,
                AnalysisStage.InputValidation,
                $"curve.json loadFactors row count ({lfElem.GetArrayLength()}) does not match halfWavelengths count ({hwCount}).",
                TrustedFrozenManifestCatalog.CurveFileName));
            return null;
        }

        var loadFactors = new double[hwCount][];
        for (int l = 0; l < hwCount; l++)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return null;
            }

            JsonElement row = lfElem[l];
            if (row.ValueKind != JsonValueKind.Array || row.GetArrayLength() != TrustedFrozenManifestCatalog.ExpectedModeCount)
            {
                errors.Add(Error(
                    ReferenceDataDiagnosticCodes.InvalidDimensions,
                    AnalysisStage.InputValidation,
                    $"curve.json loadFactors[{l}] must contain exactly {TrustedFrozenManifestCatalog.ExpectedModeCount} modes.",
                    TrustedFrozenManifestCatalog.CurveFileName));
                return null;
            }

            var modeValues = new double[TrustedFrozenManifestCatalog.ExpectedModeCount];
            for (int m = 0; m < modeValues.Length; m++)
            {
                if (!TryGetFiniteDouble(row[m], out double lambda) || lambda <= 0.0)
                {
                    errors.Add(Error(
                        ReferenceDataDiagnosticCodes.NonFiniteValue,
                        AnalysisStage.InputValidation,
                        $"curve.json loadFactors[{l}][{m}] must be strictly positive and finite.",
                        TrustedFrozenManifestCatalog.CurveFileName));
                    return null;
                }

                if (m > 0 && lambda + 1e-12 < modeValues[m - 1])
                {
                    errors.Add(Error(
                        ReferenceDataDiagnosticCodes.InvalidDimensions,
                        AnalysisStage.InputValidation,
                        $"curve.json loadFactors[{l}] is not non-decreasing at mode {m + 1} ({lambda} < {modeValues[m - 1]}).",
                        TrustedFrozenManifestCatalog.CurveFileName));
                    return null;
                }

                modeValues[m] = lambda;
            }

            loadFactors[l] = modeValues;
        }

        if (errors.Count > 0)
        {
            return null;
        }

        return new ParsedCurve(lengthUnit!, neigs, halfWavelengths, loadFactors);
    }

    private static ParsedShapesMeta? ValidateAndParseShapesMeta(
        JsonElement root,
        ParsedMetadata? meta,
        ParsedCurve? curve,
        List<Diagnostic> errors)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            errors.Add(Error(
                ReferenceDataDiagnosticCodes.InvalidDofLayout,
                AnalysisStage.Storage,
                "shapes.meta.json root must be a JSON object.",
                TrustedFrozenManifestCatalog.ShapesMetaFileName));
            return null;
        }

        string? file = TryGetString(root, "file");
        string? dataType = TryGetString(root, "dataType");
        string? byteOrder = TryGetString(root, "byteOrder");
        string? storageOrder = TryGetString(root, "storageOrder");
        string? dofOrder = TryGetString(root, "dofOrderPerTerm");

        if (!string.Equals(file, TrustedFrozenManifestCatalog.ShapesBinFileName, StringComparison.Ordinal))
        {
            errors.Add(Error(
                ReferenceDataDiagnosticCodes.InvalidDofLayout,
                AnalysisStage.Storage,
                $"shapes.meta.json file field must be '{TrustedFrozenManifestCatalog.ShapesBinFileName}' (got '{file}').",
                TrustedFrozenManifestCatalog.ShapesMetaFileName));
        }

        if (!string.Equals(dataType, "float64", StringComparison.Ordinal) ||
            !string.Equals(byteOrder, "little-endian", StringComparison.Ordinal) ||
            !string.Equals(storageOrder, "column-major", StringComparison.Ordinal))
        {
            errors.Add(Error(
                ReferenceDataDiagnosticCodes.InvalidDofLayout,
                AnalysisStage.Storage,
                $"shapes.meta.json binary layout must be float64 / little-endian / column-major (got '{dataType}' / '{byteOrder}' / '{storageOrder}').",
                TrustedFrozenManifestCatalog.ShapesMetaFileName));
        }

        if (!string.Equals(dofOrder, TrustedFrozenManifestCatalog.ExpectedDofOrderPerTerm, StringComparison.Ordinal))
        {
            errors.Add(Error(
                ReferenceDataDiagnosticCodes.InvalidDofLayout,
                AnalysisStage.ModeReconstruction,
                $"shapes.meta.json dofOrderPerTerm mismatch (got '{dofOrder}'; expected '{TrustedFrozenManifestCatalog.ExpectedDofOrderPerTerm}').",
                TrustedFrozenManifestCatalog.ShapesMetaFileName));
        }

        if (!root.TryGetProperty("shape", out JsonElement shapeElem) ||
            shapeElem.ValueKind != JsonValueKind.Array ||
            shapeElem.GetArrayLength() != 3 ||
            !TryGetExactInt32(shapeElem[0], out int dofCount) ||
            !TryGetExactInt32(shapeElem[1], out int modeCount) ||
            !TryGetExactInt32(shapeElem[2], out int lengthCount))
        {
            errors.Add(Error(
                ReferenceDataDiagnosticCodes.InvalidDimensions,
                AnalysisStage.Storage,
                "shapes.meta.json shape must be a 3-element integer array [76, 10, 100].",
                TrustedFrozenManifestCatalog.ShapesMetaFileName));
            return null;
        }

        if (dofCount != TrustedFrozenManifestCatalog.ExpectedDofCount ||
            modeCount != TrustedFrozenManifestCatalog.ExpectedModeCount ||
            lengthCount != TrustedFrozenManifestCatalog.ExpectedLengthCount)
        {
            errors.Add(Error(
                ReferenceDataDiagnosticCodes.InvalidDimensions,
                AnalysisStage.Storage,
                $"shapes.meta.json shape [{dofCount}, {modeCount}, {lengthCount}] does not match expected [76, 10, 100].",
                TrustedFrozenManifestCatalog.ShapesMetaFileName));
        }

        if (meta is not null &&
            (dofCount != meta.DofCount || modeCount != meta.ModeCount || lengthCount != meta.LengthCount))
        {
            errors.Add(Error(
                ReferenceDataDiagnosticCodes.InvalidDimensions,
                AnalysisStage.Storage,
                $"shapes.meta.json shape [{dofCount}, {modeCount}, {lengthCount}] is inconsistent with metadata.json solverConfig [{meta.DofCount}, {meta.ModeCount}, {meta.LengthCount}].",
                TrustedFrozenManifestCatalog.ShapesMetaFileName));
        }

        if (curve is not null &&
            (modeCount != curve.ModeCount || lengthCount != curve.HalfWavelengthsIn.Length))
        {
            errors.Add(Error(
                ReferenceDataDiagnosticCodes.InvalidDimensions,
                AnalysisStage.Storage,
                $"shapes.meta.json mode/length counts [{modeCount}, {lengthCount}] are inconsistent with curve.json [{curve.ModeCount}, {curve.HalfWavelengthsIn.Length}].",
                TrustedFrozenManifestCatalog.ShapesMetaFileName));
        }

        if (!root.TryGetProperty("byteLength", out JsonElement byteLenElem) ||
            !byteLenElem.TryGetInt64(out long byteLength) ||
            byteLength != TrustedFrozenManifestCatalog.ExpectedShapesByteLength)
        {
            errors.Add(Error(
                ReferenceDataDiagnosticCodes.InvalidDimensions,
                AnalysisStage.Storage,
                $"shapes.meta.json byteLength must equal {TrustedFrozenManifestCatalog.ExpectedShapesByteLength}.",
                TrustedFrozenManifestCatalog.ShapesMetaFileName));
            return null;
        }

        if (errors.Count > 0)
        {
            return null;
        }

        return new ParsedShapesMeta(dofCount, modeCount, lengthCount, byteLength);
    }

    private static SectionMesh? BuildAndVerifySectionMesh(
        ParsedMetadata meta,
        List<Diagnostic> errors,
        CancellationToken cancellationToken)
    {
        var nodes = new List<SectionNode>(meta.Nodes.Length);
        foreach (ParsedNodeRow row in meta.Nodes)
        {
            double xMm = row.XIn * TrustedFrozenManifestCatalog.InchToMillimeter;
            double zMm = row.ZIn * TrustedFrozenManifestCatalog.InchToMillimeter;
            nodes.Add(new SectionNode(row.Id, xMm, zMm, row.DofFlags));
        }

        var strips = new List<SectionStrip>(meta.Strips.Length);
        foreach (ParsedStripRow row in meta.Strips)
        {
            double tMm = row.ThicknessIn * TrustedFrozenManifestCatalog.InchToMillimeter;
            (string regionId, SectionRegionKind regionKind) = ClassifyOfficialCStrip(row.Id);
            strips.Add(new SectionStrip(
                id: row.Id,
                startNodeId: row.StartNodeId,
                endNodeId: row.EndNodeId,
                thicknessMm: tMm,
                materialId: meta.Material.CanonicalMaterial.Id,
                regionId: regionId,
                regionKind: regionKind));
        }

        var customDef = new CustomSectionDefinition(
            nodes: nodes,
            strips: strips,
            declaredTopology: SectionTopologyKind.Open,
            preserveInputOrdering: true,
            sourceNote: "Frozen official_batchcufsm5 MATLAB benchmark section converted from inches to canonical mm (x25.4).");

        var sectionDef = SectionDefinition.FromCustomMesh(
            id: TrustedFrozenManifestCatalog.OfficialModelId,
            name: "Official CUFSM5 C-Section (Read-Only Reference)",
            customDefinition: customDef);

        OperationResult<SectionMesh> meshResult = SectionMeshBuilder.BuildMesh(sectionDef, cancellationToken);
        if (!meshResult.IsSuccess || meshResult.Value is null)
        {
            errors.AddRange(meshResult.Diagnostics);
            return null;
        }

        // Cross-check converted SI area against metadata.json sectionProperties.A * 25.4^2
        OperationResult<SectionPropertiesResult> propsResult = SectionPropertiesCalculator.ComputeProperties(meshResult.Value, cancellationToken);
        if (!propsResult.IsSuccess || propsResult.Value is null)
        {
            errors.AddRange(propsResult.Diagnostics);
            return null;
        }

        double expectedAreaMm2 = meta.ExpectedAreaIn2 * TrustedFrozenManifestCatalog.InchToMillimeter * TrustedFrozenManifestCatalog.InchToMillimeter;
        double areaRelDiff = Math.Abs(propsResult.Value.AreaMm2 - expectedAreaMm2) / expectedAreaMm2;
        if (areaRelDiff > 1e-9)
        {
            errors.Add(Error(
                ReferenceDataDiagnosticCodes.InvalidUnits,
                AnalysisStage.SectionProperties,
                $"Converted SI section area ({propsResult.Value.AreaMm2:G12} mm^2) disagrees with metadata.json A ({expectedAreaMm2:G12} mm^2, relDiff={areaRelDiff:E3}).",
                TrustedFrozenManifestCatalog.MetadataFileName));
            return null;
        }

        return meshResult.Value;
    }

    private static ReferenceStressResult? BuildAndVerifyReferenceStress(
        SectionMesh mesh,
        ParsedMetadata meta,
        List<Diagnostic> errors,
        CancellationToken cancellationToken)
    {
        NodalStressEntry[] nodalEntries = meta.Nodes
            .Select(n => new NodalStressEntry(n.Id, n.StressKsi * TrustedFrozenManifestCatalog.KsiToMegapascal))
            .ToArray();

        LoadingDefinition loading = LoadingDefinition.FromNodalStresses(
            id: "official_batchcufsm5_uniform_50ksi",
            nodalStresses: nodalEntries,
            source: "official_batchcufsm5 nodeBeforeStripmain uniform +50 ksi converted to MPa",
            description: "Uniform axial compression (+50 ksi = +344.73786465841806 MPa) across all 19 nodes.");

        OperationResult<ReferenceStressResult> stressResult = ReferenceStressBuilder.BuildReferenceStress(mesh, loading, cancellationToken);
        if (!stressResult.IsSuccess || stressResult.Value is null)
        {
            errors.AddRange(stressResult.Diagnostics);
            return null;
        }

        double expectedForceN = meta.ExpectedYieldAxialForceKip * TrustedFrozenManifestCatalog.KipToNewton;
        double forceRelDiff = Math.Abs(stressResult.Value.ReferenceAxialForceN - expectedForceN) / expectedForceN;
        if (forceRelDiff > 1e-9)
        {
            errors.Add(Error(
                ReferenceDataDiagnosticCodes.InvalidUnits,
                AnalysisStage.ReferenceStress,
                $"Converted SI reference axial force ({stressResult.Value.ReferenceAxialForceN:G12} N) disagrees with metadata.json yieldMPOutputs.P ({expectedForceN:G12} N, relDiff={forceRelDiff:E3}).",
                TrustedFrozenManifestCatalog.MetadataFileName));
            return null;
        }

        return stressResult.Value;
    }

    private static (string RegionId, SectionRegionKind Kind) ClassifyOfficialCStrip(int stripId) => stripId switch
    {
        <= 2 => ("lip-bottom", SectionRegionKind.Lip),
        <= 6 => ("flange-bottom", SectionRegionKind.Flange),
        <= 12 => ("web", SectionRegionKind.Web),
        <= 16 => ("flange-top", SectionRegionKind.Flange),
        _ => ("lip-top", SectionRegionKind.Lip)
    };

    private static string? TryGetString(JsonElement obj, string name)
        => obj.TryGetProperty(name, out JsonElement p) && p.ValueKind == JsonValueKind.String
            ? p.GetString()
            : null;

    private static bool TryGetBool(JsonElement obj, string name, out bool value)
    {
        if (obj.TryGetProperty(name, out JsonElement p) && p.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            value = p.GetBoolean();
            return true;
        }

        value = false;
        return false;
    }

    private static bool TryGetFiniteDouble(JsonElement obj, string name, out double value)
    {
        if (obj.TryGetProperty(name, out JsonElement p))
        {
            return TryGetFiniteDouble(p, out value);
        }

        value = 0.0;
        return false;
    }

    private static bool TryGetFiniteDouble(JsonElement elem, out double value)
    {
        if (elem.ValueKind == JsonValueKind.Number && elem.TryGetDouble(out double d) && double.IsFinite(d))
        {
            value = d;
            return true;
        }

        value = 0.0;
        return false;
    }

    private static bool TryGetExactInt32(JsonElement obj, string name, out int value)
    {
        if (obj.TryGetProperty(name, out JsonElement p))
        {
            return TryGetExactInt32(p, out value);
        }

        value = 0;
        return false;
    }

    private static bool TryGetExactInt32(JsonElement elem, out int value)
    {
        if (elem.ValueKind == JsonValueKind.Number)
        {
            if (elem.TryGetInt32(out int i))
            {
                value = i;
                return true;
            }

            if (elem.TryGetDouble(out double d) && double.IsFinite(d))
            {
                double rounded = Math.Round(d);
                if (Math.Abs(d - rounded) <= 1e-12 && rounded >= int.MinValue && rounded <= int.MaxValue)
                {
                    value = (int)rounded;
                    return true;
                }
            }
        }

        value = 0;
        return false;
    }

    private static Diagnostic Error(string code, AnalysisStage stage, string reason, string? entityId = null)
        => Diagnostic.Create(code, DiagnosticSeverity.Error, stage, reason, caseId: TrustedFrozenManifestCatalog.OfficialDatasetId, entityId: entityId);

    private static OperationResult<VerifiedFrozenReferenceDataset> CancelledResult()
        => OperationResult<VerifiedFrozenReferenceDataset>.Cancelled([
            Diagnostic.Create(
                ReferenceDataDiagnosticCodes.ImportCancelled,
                DiagnosticSeverity.Info,
                AnalysisStage.Storage,
                "Frozen reference decoding was cancelled.",
                caseId: TrustedFrozenManifestCatalog.OfficialDatasetId)
        ]);
}
