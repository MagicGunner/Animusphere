using System.Numerics;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Reconstruction;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.Modes.Scene;

/// <summary>
/// Strict product-path adapter converting a single-source <see cref="ResolvedEigenpair"/>
/// into a renderer-ready <see cref="ModeRenderScene"/> via Task F <see cref="ModeShapeSampler"/>.
/// Never reads external files, never clamps indices, never interpolates missing vectors,
/// and never falls back to synthetic data.
/// </summary>
public static class ResolvedEigenpairSceneAdapter
{
    public static OperationResult<ModeRenderScene> ValidateAndSample(
        ResolvedEigenpair resolved,
        WorkspaceResultDescriptor activeResult,
        ModeSelectionKey expectedKey,
        int longitudinalSegmentsPerHalfWave,
        int transverseSegmentsPerStrip,
        bool reverseLongitudinalDisplay,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(resolved);
        ArgumentNullException.ThrowIfNull(activeResult);
        ArgumentNullException.ThrowIfNull(expectedKey);

        Diagnostic? validationFailure = ValidatePairingInvariants(resolved, activeResult, expectedKey);
        if (validationFailure is not null)
        {
            return OperationResult<ModeRenderScene>.Failed([validationFailure]);
        }

        if (longitudinalSegmentsPerHalfWave < 2 || transverseSegmentsPerStrip < 1)
        {
            return OperationResult<ModeRenderScene>.Failed([
                Diagnostic.Create(
                    ModesDiagnosticCodes.SamplingFailed,
                    DiagnosticSeverity.Error,
                    AnalysisStage.ModeReconstruction,
                    $"Invalid Task F sampling density (long={longitudinalSegmentsPerHalfWave}, trans={transverseSegmentsPerStrip}).")
            ]);
        }

        try
        {
            string caseId = $"{resolved.Provenance.DatasetId}/{resolved.Provenance.ModelId}/len_{expectedKey.DisplayLengthOrdinal:D3}/m{expectedKey.OriginalModeNumber}";
            var request = new ModeSamplingRequest(
                caseId: caseId,
                mesh: resolved.Mesh,
                mode: resolved.Mode,
                lengthKind: resolved.LengthKind,
                lengthMm: resolved.LengthMm,
                endCondition: resolved.EndCondition,
                longitudinalSegmentsPerHalfWave: longitudinalSegmentsPerHalfWave,
                transverseSegmentsPerStrip: transverseSegmentsPerStrip,
                crossSectionSlicePositionsXi: [0.5]);

            SampledModeMesh sampled = ModeShapeSampler.SampleMode(request, cancellationToken);
            if (!sampled.IsValid || sampled.Vertices.Count == 0 || sampled.Triangles.Count == 0)
            {
                return OperationResult<ModeRenderScene>.Failed([
                    Diagnostic.Create(
                        ModesDiagnosticCodes.SamplingFailed,
                        DiagnosticSeverity.Error,
                        AnalysisStage.ModeReconstruction,
                        "Task F ModeShapeSampler returned an invalid or empty sampled mesh.")
                ]);
            }

            bool applyReverse = reverseLongitudinalDisplay
                && resolved.EndCondition == EndConditionKind.SimplySupportedClamped
                && resolved.LengthKind == LengthParameterKind.PhysicalMemberLength;

            if (applyReverse)
            {
                sampled = ModeShapeSampler.ReverseLongitudinalDisplay(sampled);
            }

            ModeClassificationStatus effectiveStatus = resolved.Mode.Classification.Status == ModeClassificationStatus.Unclassified
                ? ModeClassificationStatus.Unclassified
                : activeResult.SummaryClassificationStatus;

            string classificationNotice = !string.IsNullOrWhiteSpace(resolved.Mode.Classification.UnclassifiedReason)
                ? resolved.Mode.Classification.UnclassifiedReason
                : activeResult.ClassificationNotice;

            ModeRenderScene scene = BuildFromSampledMesh(
                resolved,
                sampled,
                effectiveStatus,
                classificationNotice,
                applyReverse,
                displayedComponentGroup: null);

            return OperationResult<ModeRenderScene>.Succeeded(scene);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return OperationResult<ModeRenderScene>.Failed([
                Diagnostic.Create(
                    ModesDiagnosticCodes.SamplingFailed,
                    DiagnosticSeverity.Error,
                    AnalysisStage.ModeReconstruction,
                    $"Task F 3D mode reconstruction failed: {ex.Message}")
            ]);
        }
    }

    /// <summary>
    /// Samples an optional single-root cFSM component vector in raw <see cref="DofMap"/> order,
    /// preserving its projection scale during Task F reconstruction and applying visual normalization
    /// only in the 3D display layer. Strictly forbids cluster component display and never mutates
    /// the original <see cref="BucklingMode.RawEigenvector"/> or ordinary FSM Unclassified status.
    /// </summary>
    public static OperationResult<ModeRenderScene> ValidateAndSampleComponent(
        ResolvedEigenpair resolved,
        WorkspaceResultDescriptor activeResult,
        ModeSelectionKey expectedKey,
        CfsmDecompositionResult decomposition,
        CfsmModalGroup componentGroup,
        int longitudinalSegmentsPerHalfWave,
        int transverseSegmentsPerStrip,
        bool reverseLongitudinalDisplay,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(resolved);
        ArgumentNullException.ThrowIfNull(activeResult);
        ArgumentNullException.ThrowIfNull(expectedKey);
        ArgumentNullException.ThrowIfNull(decomposition);

        Diagnostic? validationFailure = ValidatePairingInvariants(resolved, activeResult, expectedKey);
        if (validationFailure is not null)
        {
            return OperationResult<ModeRenderScene>.Failed([validationFailure]);
        }

        if (decomposition.Status != CfsmDecompositionStatus.Available)
        {
            return OperationResult<ModeRenderScene>.Failed([
                Diagnostic.Create(
                    ModesDiagnosticCodes.SamplingFailed,
                    DiagnosticSeverity.Error,
                    AnalysisStage.ModeReconstruction,
                    $"Component shape display requires Available cFSM decomposition status (actual: {decomposition.Status}).")
            ]);
        }

        if (decomposition.OriginalLengthIndex != expectedKey.OriginalLengthIndex)
        {
            return OperationResult<ModeRenderScene>.Failed([
                Diagnostic.Create(
                    ModesDiagnosticCodes.CrossSourceMismatch,
                    DiagnosticSeverity.Error,
                    AnalysisStage.ModeReconstruction,
                    $"Decomposition length index {decomposition.OriginalLengthIndex} does not match selection key length index {expectedKey.OriginalLengthIndex}.")
            ]);
        }

        if (decomposition.OriginalModeNumbers.Count != 1 ||
            decomposition.OriginalModeNumbers[0] != expectedKey.OriginalModeNumber)
        {
            return OperationResult<ModeRenderScene>.Failed([
                Diagnostic.Create(
                    ModesDiagnosticCodes.SamplingFailed,
                    DiagnosticSeverity.Error,
                    AnalysisStage.ModeReconstruction,
                    "Cluster cFSM results do not expose arbitrary basis component shapes; inspect the real ordered eigenmode shape instead.")
            ]);
        }

        CfsmGroupContribution? contribution = decomposition.Contributions.FirstOrDefault(c => c.Group == componentGroup);
        if (contribution?.ComponentVector is not { } componentMemory || componentMemory.IsEmpty)
        {
            return OperationResult<ModeRenderScene>.Failed([
                Diagnostic.Create(
                    ModesDiagnosticCodes.MissingEigenvector,
                    DiagnosticSeverity.Error,
                    AnalysisStage.ModeReconstruction,
                    $"cFSM component vector for group '{componentGroup}' is absent.")
            ]);
        }

        ReadOnlySpan<double> compSpan = componentMemory.Span;
        if (compSpan.Length != resolved.Mode.DofMap.TotalDofCount)
        {
            return OperationResult<ModeRenderScene>.Failed([
                Diagnostic.Create(
                    ModesDiagnosticCodes.InvalidEigenvector,
                    DiagnosticSeverity.Error,
                    AnalysisStage.ModeReconstruction,
                    $"cFSM component vector length {compSpan.Length} does not match DofMap.TotalDofCount {resolved.Mode.DofMap.TotalDofCount}.")
            ]);
        }

        double maxAbs = 0.0;
        for (int i = 0; i < compSpan.Length; i++)
        {
            double v = compSpan[i];
            if (!double.IsFinite(v))
            {
                return OperationResult<ModeRenderScene>.Failed([
                    Diagnostic.Create(
                        ModesDiagnosticCodes.InvalidEigenvector,
                        DiagnosticSeverity.Error,
                        AnalysisStage.ModeReconstruction,
                        $"cFSM component vector contains non-finite entry at DOF index {i}.")
                ]);
            }

            double a = Math.Abs(v);
            if (a > maxAbs)
            {
                maxAbs = a;
            }
        }

        if (maxAbs <= 1e-15)
        {
            return OperationResult<ModeRenderScene>.Failed([
                Diagnostic.Create(
                    ModesDiagnosticCodes.MissingEigenvector,
                    DiagnosticSeverity.Error,
                    AnalysisStage.ModeReconstruction,
                    $"cFSM component vector for group '{componentGroup}' has zero norm and cannot be displayed.")
            ]);
        }

        if (longitudinalSegmentsPerHalfWave < 2 || transverseSegmentsPerStrip < 1)
        {
            return OperationResult<ModeRenderScene>.Failed([
                Diagnostic.Create(
                    ModesDiagnosticCodes.SamplingFailed,
                    DiagnosticSeverity.Error,
                    AnalysisStage.ModeReconstruction,
                    $"Invalid Task F sampling density (long={longitudinalSegmentsPerHalfWave}, trans={transverseSegmentsPerStrip}).")
            ]);
        }

        try
        {
            // Keep raw DofMap-ordered component vector at its original projection scale;
            // visual scaling occurs strictly inside BuildFromSampledMesh / renderer.
            BucklingMode originalMode = resolved.Mode;
            var componentMode = new BucklingMode(
                modeIndex: originalMode.ModeIndex,
                loadFactorLambda: originalMode.LoadFactorLambda,
                criticalAxialForceN: originalMode.CriticalAxialForceN,
                criticalMomentXMxNmm: originalMode.CriticalMomentXMxNmm,
                criticalMomentZMzNmm: originalMode.CriticalMomentZMzNmm,
                rawEigenvector: compSpan.ToArray(),
                dofMap: originalMode.DofMap,
                normalizationRule: originalMode.NormalizationRule,
                preNormalizationScale: originalMode.PreNormalizationScale,
                normalizedResidual: originalMode.NormalizedResidual,
                clusterId: originalMode.ClusterId,
                classification: ModeClassificationResult.CreateUnclassified(
                    originalMode.Classification.UnclassifiedReason ?? activeResult.ClassificationNotice));

            string caseId = $"{resolved.Provenance.DatasetId}/{resolved.Provenance.ModelId}/len_{expectedKey.DisplayLengthOrdinal:D3}/m{expectedKey.OriginalModeNumber}/cfsm_{componentGroup}";
            var request = new ModeSamplingRequest(
                caseId: caseId,
                mesh: resolved.Mesh,
                mode: componentMode,
                lengthKind: resolved.LengthKind,
                lengthMm: resolved.LengthMm,
                endCondition: resolved.EndCondition,
                longitudinalSegmentsPerHalfWave: longitudinalSegmentsPerHalfWave,
                transverseSegmentsPerStrip: transverseSegmentsPerStrip,
                crossSectionSlicePositionsXi: [0.5]);

            SampledModeMesh sampled = ModeShapeSampler.SampleMode(request, cancellationToken);
            if (!sampled.IsValid || sampled.Vertices.Count == 0 || sampled.Triangles.Count == 0)
            {
                return OperationResult<ModeRenderScene>.Failed([
                    Diagnostic.Create(
                        ModesDiagnosticCodes.SamplingFailed,
                        DiagnosticSeverity.Error,
                        AnalysisStage.ModeReconstruction,
                        "Task F ModeShapeSampler returned an invalid or empty sampled mesh for cFSM component.")
                ]);
            }

            bool applyReverse = reverseLongitudinalDisplay
                && resolved.EndCondition == EndConditionKind.SimplySupportedClamped
                && resolved.LengthKind == LengthParameterKind.PhysicalMemberLength;

            if (applyReverse)
            {
                sampled = ModeShapeSampler.ReverseLongitudinalDisplay(sampled);
            }

            ModeClassificationStatus effectiveStatus = originalMode.Classification.Status == ModeClassificationStatus.Unclassified
                ? ModeClassificationStatus.Unclassified
                : activeResult.SummaryClassificationStatus;

            string classificationNotice = !string.IsNullOrWhiteSpace(originalMode.Classification.UnclassifiedReason)
                ? originalMode.Classification.UnclassifiedReason
                : activeResult.ClassificationNotice;

            ModeRenderScene scene = BuildFromSampledMesh(
                resolved,
                sampled,
                effectiveStatus,
                classificationNotice,
                applyReverse,
                displayedComponentGroup: componentGroup);

            return OperationResult<ModeRenderScene>.Succeeded(scene);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return OperationResult<ModeRenderScene>.Failed([
                Diagnostic.Create(
                    ModesDiagnosticCodes.SamplingFailed,
                    DiagnosticSeverity.Error,
                    AnalysisStage.ModeReconstruction,
                    $"Task F 3D cFSM component reconstruction failed: {ex.Message}")
            ]);
        }
    }

    private static Diagnostic? ValidatePairingInvariants(
        ResolvedEigenpair resolved,
        WorkspaceResultDescriptor activeResult,
        ModeSelectionKey expectedKey)
    {
        if (!Equals(resolved.Key, expectedKey))
        {
            return Diagnostic.Create(
                ModesDiagnosticCodes.CrossSourceMismatch,
                DiagnosticSeverity.Error,
                AnalysisStage.ModeReconstruction,
                "Resolved eigenpair selection key does not match the requested selection key.");
        }

        ResultProvenanceDescriptor activeProv = activeResult.Provenance;
        ResultProvenanceDescriptor resProv = resolved.Provenance;
        if (resProv.SourceKind != activeProv.SourceKind ||
            !string.Equals(resProv.DatasetId, activeProv.DatasetId, StringComparison.Ordinal) ||
            !string.Equals(resProv.ModelId, activeProv.ModelId, StringComparison.Ordinal) ||
            !string.Equals(resProv.ResultDigestSha256, activeProv.ResultDigestSha256, StringComparison.Ordinal) ||
            resProv.SourceKind != expectedKey.SourceKind ||
            !string.Equals(resProv.DatasetId, expectedKey.DatasetId, StringComparison.Ordinal) ||
            !string.Equals(resProv.ModelId, expectedKey.ModelId, StringComparison.Ordinal) ||
            !string.Equals(resProv.ResultDigestSha256, expectedKey.ResultDigestSha256, StringComparison.Ordinal))
        {
            return Diagnostic.Create(
                ModesDiagnosticCodes.CrossSourceMismatch,
                DiagnosticSeverity.Error,
                AnalysisStage.ModeReconstruction,
                "Resolved eigenpair provenance does not match the active workspace result.");
        }

        if (resolved.LengthKind != expectedKey.LengthKind)
        {
            return Diagnostic.Create(
                ModesDiagnosticCodes.CrossSourceMismatch,
                DiagnosticSeverity.Error,
                AnalysisStage.ModeReconstruction,
                $"Resolved length kind '{resolved.LengthKind}' does not match selection key length kind '{expectedKey.LengthKind}'.");
        }

        if (resolved.Mode.ModeIndex != expectedKey.OriginalModeNumber)
        {
            return Diagnostic.Create(
                ModesDiagnosticCodes.CrossSourceMismatch,
                DiagnosticSeverity.Error,
                AnalysisStage.ModeReconstruction,
                $"Resolved mode number #{resolved.Mode.ModeIndex} does not match requested original mode #{expectedKey.OriginalModeNumber}.");
        }

        if (!string.IsNullOrWhiteSpace(activeResult.BoundMeshHash) &&
            !string.Equals(resolved.Mesh.ContentHash, activeResult.BoundMeshHash, StringComparison.Ordinal))
        {
            return Diagnostic.Create(
                ModesDiagnosticCodes.CrossSourceMismatch,
                DiagnosticSeverity.Error,
                AnalysisStage.ModeReconstruction,
                "Resolved SectionMesh content hash does not match the active result's bound mesh hash.");
        }

        if (activeResult.AnalysisResult is { } activeAnalysis)
        {
            if (expectedKey.OriginalLengthIndex < 0 || expectedKey.OriginalLengthIndex >= activeAnalysis.Points.Count)
            {
                return Diagnostic.Create(
                    ModesDiagnosticCodes.SelectionIndexOutOfRange,
                    DiagnosticSeverity.Error,
                    AnalysisStage.ModeReconstruction,
                    $"Original length index {expectedKey.OriginalLengthIndex} is out of range for active run ({activeAnalysis.Points.Count} points).");
            }

            LengthAnalysisPointResult runPoint = activeAnalysis.Points[expectedKey.OriginalLengthIndex];
            if (!K2StressSummaryHelper.IsPointCertified(runPoint))
            {
                return Diagnostic.Create(
                    ModesDiagnosticCodes.MissingEigenvector,
                    DiagnosticSeverity.Error,
                    AnalysisStage.ModeReconstruction,
                    $"Length point #{expectedKey.DisplayLengthOrdinal} has non-certified status '{runPoint.BucklingStatus}'; only certified positive modes may bind to 3D.");
            }

            if (runPoint.LengthKind != resolved.LengthKind ||
                Math.Abs(runPoint.LengthMm - resolved.LengthMm) > 1e-9 * Math.Max(1.0, Math.Abs(runPoint.LengthMm)) ||
                runPoint.EndCondition != resolved.EndCondition ||
                !runPoint.LongitudinalTerms.SequenceEqual(resolved.LongitudinalTerms))
            {
                return Diagnostic.Create(
                    ModesDiagnosticCodes.CrossSourceMismatch,
                    DiagnosticSeverity.Error,
                    AnalysisStage.ModeReconstruction,
                    "Resolved half-wavelength or boundary metadata does not match the exact point of the active run.");
            }

            BucklingMode? runMode = runPoint.Modes.FirstOrDefault(m => m.ModeIndex == expectedKey.OriginalModeNumber);
            if (runMode is null ||
                runMode.ClusterId != resolved.Mode.ClusterId ||
                BitConverter.DoubleToInt64Bits(runMode.LoadFactorLambda) != BitConverter.DoubleToInt64Bits(resolved.Mode.LoadFactorLambda) ||
                !runMode.RawEigenvector.Span.SequenceEqual(resolved.Mode.RawEigenvector.Span))
            {
                return Diagnostic.Create(
                    ModesDiagnosticCodes.CrossSourceMismatch,
                    DiagnosticSeverity.Error,
                    AnalysisStage.ModeReconstruction,
                    "Resolved eigenpair does not match the exact mode stored at this length index in the active run.");
            }
        }

        ReadOnlySpan<double> raw = resolved.Mode.RawEigenvector.Span;
        if (raw.IsEmpty)
        {
            return Diagnostic.Create(
                ModesDiagnosticCodes.MissingEigenvector,
                DiagnosticSeverity.Error,
                AnalysisStage.ModeReconstruction,
                "Resolved eigenpair contains an empty eigenvector; synthetic fallback or interpolation is forbidden.");
        }

        if (raw.Length != resolved.Mode.DofMap.TotalDofCount)
        {
            return Diagnostic.Create(
                ModesDiagnosticCodes.InvalidEigenvector,
                DiagnosticSeverity.Error,
                AnalysisStage.ModeReconstruction,
                $"Eigenvector length {raw.Length} does not match DofMap.TotalDofCount {resolved.Mode.DofMap.TotalDofCount}.");
        }

        if (!double.IsFinite(resolved.Mode.LoadFactorLambda) || !double.IsFinite(resolved.LengthMm) || resolved.LengthMm <= 0.0)
        {
            return Diagnostic.Create(
                ModesDiagnosticCodes.InvalidEigenvector,
                DiagnosticSeverity.Error,
                AnalysisStage.ModeReconstruction,
                "Resolved eigenpair has non-finite load factor lambda or invalid length.");
        }

        double maxAbs = 0.0;
        for (int i = 0; i < raw.Length; i++)
        {
            double v = raw[i];
            if (!double.IsFinite(v))
            {
                return Diagnostic.Create(
                    ModesDiagnosticCodes.InvalidEigenvector,
                    DiagnosticSeverity.Error,
                    AnalysisStage.ModeReconstruction,
                    $"Eigenvector contains non-finite component at DOF index {i}.");
            }

            double a = Math.Abs(v);
            if (a > maxAbs)
            {
                maxAbs = a;
            }
        }

        if (maxAbs <= 1e-15)
        {
            return Diagnostic.Create(
                ModesDiagnosticCodes.MissingEigenvector,
                DiagnosticSeverity.Error,
                AnalysisStage.ModeReconstruction,
                "Resolved eigenvector has zero norm and cannot be displayed.");
        }

        if (resolved.Mesh.Nodes.Count == 0 || resolved.Mesh.Strips.Count == 0)
        {
            return Diagnostic.Create(
                ModesDiagnosticCodes.InvalidEigenvector,
                DiagnosticSeverity.Error,
                AnalysisStage.ModeReconstruction,
                "Resolved SectionMesh contains no nodes or strips.");
        }

        if (!resolved.Mesh.Nodes.Select(n => n.Id).SequenceEqual(resolved.Mode.DofMap.ExternalNodeIds))
        {
            return Diagnostic.Create(
                ModesDiagnosticCodes.InvalidEigenvector,
                DiagnosticSeverity.Error,
                AnalysisStage.ModeReconstruction,
                "Resolved SectionMesh node ordering does not match Mode.DofMap.ExternalNodeIds.");
        }

        if (!resolved.LongitudinalTerms.SequenceEqual(resolved.Mode.DofMap.LongitudinalTerms))
        {
            return Diagnostic.Create(
                ModesDiagnosticCodes.InvalidEigenvector,
                DiagnosticSeverity.Error,
                AnalysisStage.ModeReconstruction,
                "Resolved longitudinal terms do not match Mode.DofMap.LongitudinalTerms.");
        }

        return null;
    }

    private static ModeRenderScene BuildFromSampledMesh(
        ResolvedEigenpair eigenpair,
        SampledModeMesh sampledMesh,
        ModeClassificationStatus classificationStatus,
        string classificationNotice,
        bool isReversed,
        CfsmModalGroup? displayedComponentGroup)
    {
        SectionMesh sectionMesh = eigenpair.Mesh;
        int stripCount = sectionMesh.Strips.Count;
        int vertexCount = sampledMesh.Vertices.Count;
        int triangleCount = sampledMesh.Triangles.Count;

        int verticesPerStrip = vertexCount / stripCount;
        int trianglesPerStrip = triangleCount / stripCount;

        int transStations = DetectTransverseStationCount(sampledMesh.Vertices, verticesPerStrip);
        int longStations = verticesPerStrip / transStations;
        if (longStations < 2 || transStations < 2 || longStations * transStations != verticesPerStrip)
        {
            throw new InvalidOperationException(
                $"Unexpected Task F vertex grid layout: verticesPerStrip={verticesPerStrip}, transStations={transStations}, longStations={longStations}.");
        }

        int longSegments = longStations - 1;
        int transSegments = transStations - 1;

        var refPositions = new Vector3[vertexCount];
        var unscaledDisp = new Vector3[vertexCount];
        var normalizedDisp = new Vector3[vertexCount];
        var magnitudes = new float[vertexCount];
        var xiArray = new float[vertexCount];
        var etaArray = new float[vertexCount];

        Vector3 minPt = new(float.PositiveInfinity);
        Vector3 maxPt = new(float.NegativeInfinity);
        double maxMag = 0.0;

        for (int i = 0; i < vertexCount; i++)
        {
            SampledModeVertex v = sampledMesh.Vertices[i];
            var p = new Vector3((float)v.ReferencePositionMm.XMm, (float)v.ReferencePositionMm.YMm, (float)v.ReferencePositionMm.ZMm);
            refPositions[i] = p;
            minPt = Vector3.Min(minPt, p);
            maxPt = Vector3.Max(maxPt, p);

            double dx = v.UnscaledDisplacement.X;
            double dy = v.UnscaledDisplacement.Y;
            double dz = v.UnscaledDisplacement.Z;
            unscaledDisp[i] = new Vector3((float)dx, (float)dy, (float)dz);

            double mag = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (mag > maxMag)
            {
                maxMag = mag;
            }

            xiArray[i] = (float)v.LongitudinalNormalizedXi;
            etaArray[i] = (float)v.TransverseNormalizedEta;
        }

        double invMaxMag = maxMag > 1e-15 ? 1.0 / maxMag : 0.0;
        for (int i = 0; i < vertexCount; i++)
        {
            SampledModeVertex v = sampledMesh.Vertices[i];
            double dx = v.UnscaledDisplacement.X * invMaxMag;
            double dy = v.UnscaledDisplacement.Y * invMaxMag;
            double dz = v.UnscaledDisplacement.Z * invMaxMag;
            normalizedDisp[i] = new Vector3((float)dx, (float)dy, (float)dz);
            magnitudes[i] = (float)Math.Clamp(Math.Sqrt(dx * dx + dy * dy + dz * dz), 0.0, 1.0);
        }

        float sizeX = maxPt.X - minPt.X;
        float sizeZ = maxPt.Z - minPt.Z;
        float charSectionSize = MathF.Max(10f, MathF.Max(sizeX, sizeZ));
        float visualRefAmpMm = charSectionSize * 0.16f;
        Vector3 center = (minPt + maxPt) * 0.5f;
        float boundingRadius = MathF.Max(charSectionSize, Vector3.Distance(minPt, maxPt) * 0.5f);

        var stripInfos = new ModeRenderStripInfo[stripCount];
        var stripIdToIndex = new Dictionary<int, int>(stripCount);
        for (int s = 0; s < stripCount; s++)
        {
            SectionStrip strip = sectionMesh.Strips[s];
            stripIdToIndex[strip.Id] = s;
            stripInfos[s] = new ModeRenderStripInfo(
                StripIndex: s,
                StripId: strip.Id,
                StartNodeId: strip.StartNodeId,
                EndNodeId: strip.EndNodeId,
                ThicknessMm: strip.ThicknessMm,
                RegionId: strip.RegionId,
                RegionKind: strip.RegionKind);
        }

        var triangles = new ModeRenderTriangle[triangleCount];
        int trisPerRow = transSegments * 2;
        for (int t = 0; t < triangleCount; t++)
        {
            SampledModeTriangle src = sampledMesh.Triangles[t];
            int stripIdx = stripIdToIndex.TryGetValue(src.StripId, out int idx) ? idx : t / Math.Max(1, trianglesPerStrip);
            int localTri = t % Math.Max(1, trianglesPerStrip);
            int longSeg = localTri / Math.Max(1, trisPerRow);
            SectionRegionKind regionKind = stripInfos[stripIdx].RegionKind;
            triangles[t] = new ModeRenderTriangle(
                src.VertexIndex0,
                src.VertexIndex1,
                src.VertexIndex2,
                src.StripId,
                stripIdx,
                src.RegionId,
                regionKind,
                longSeg);
        }

        int stripRingStep = Math.Max(1, longSegments / 16);
        int fineLongStep = longSegments > 80 ? Math.Max(1, longSegments / 40) : 1;
        int overlayRingStep = Math.Max(1, longSegments / 6);

        var stripEdges = new List<ModeRenderEdge>(stripCount * (longSegments * 2 + 24));
        var fineEdges = new List<ModeRenderEdge>(stripCount * (longSegments * transStations + (longStations / fineLongStep + 1) * transSegments));
        var overlayEdges = new List<ModeRenderEdge>(stripCount * (longSegments + 10));

        var emittedLongitudinalNodeIds = new HashSet<int>();
        var emittedOverlayNodeIds = new HashSet<int>();

        for (int s = 0; s < stripCount; s++)
        {
            SectionStrip strip = sectionMesh.Strips[s];
            int stripBase = s * verticesPerStrip;

            bool emitStartLongitudinal = emittedLongitudinalNodeIds.Add(strip.StartNodeId);
            bool emitEndLongitudinal = emittedLongitudinalNodeIds.Add(strip.EndNodeId);
            bool emitStartOverlay = emittedOverlayNodeIds.Add(strip.StartNodeId);
            bool emitEndOverlay = emittedOverlayNodeIds.Add(strip.EndNodeId);

            for (int i = 0; i < longSegments; i++)
            {
                int row0 = stripBase + i * transStations;
                int row1 = row0 + transStations;

                if (emitStartLongitudinal)
                {
                    stripEdges.Add(new ModeRenderEdge(row0, row1, strip.Id, IsStripBoundaryEdge: true));
                }

                if (emitEndLongitudinal)
                {
                    stripEdges.Add(new ModeRenderEdge(row0 + transSegments, row1 + transSegments, strip.Id, IsStripBoundaryEdge: true));
                }

                if (emitStartOverlay && (stripCount <= 28 || (s % 2 == 0)))
                {
                    overlayEdges.Add(new ModeRenderEdge(row0, row1, strip.Id, IsStripBoundaryEdge: true));
                }

                if (emitEndOverlay && (stripCount <= 28 || (s % 2 == 0)))
                {
                    overlayEdges.Add(new ModeRenderEdge(row0 + transSegments, row1 + transSegments, strip.Id, IsStripBoundaryEdge: true));
                }
            }

            for (int i = 0; i < longStations; i++)
            {
                int row = stripBase + i * transStations;
                bool isEnd = i == 0 || i == longSegments;

                if (isEnd || (i % stripRingStep) == 0)
                {
                    for (int j = 0; j < transSegments; j++)
                    {
                        stripEdges.Add(new ModeRenderEdge(row + j, row + j + 1, strip.Id, IsStripBoundaryEdge: true));
                    }
                }

                if (isEnd || (i % overlayRingStep) == 0)
                {
                    overlayEdges.Add(new ModeRenderEdge(row, row + transSegments, strip.Id, IsStripBoundaryEdge: true));
                }
            }

            for (int i = 0; i < longSegments; i++)
            {
                int row0 = stripBase + i * transStations;
                int row1 = row0 + transStations;
                for (int j = 0; j < transStations; j++)
                {
                    if (j == 0 && !emitStartLongitudinal) continue;
                    if (j == transSegments && !emitEndLongitudinal) continue;
                    fineEdges.Add(new ModeRenderEdge(row0 + j, row1 + j, strip.Id, IsStripBoundaryEdge: j == 0 || j == transSegments));
                }
            }

            for (int i = 0; i < longStations; i += fineLongStep)
            {
                int row = stripBase + i * transStations;
                for (int j = 0; j < transSegments; j++)
                {
                    fineEdges.Add(new ModeRenderEdge(row + j, row + j + 1, strip.Id, IsStripBoundaryEdge: i == 0 || i == longSegments));
                }
            }

            if ((longStations - 1) % fineLongStep != 0)
            {
                int lastRow = stripBase + longSegments * transStations;
                for (int j = 0; j < transSegments; j++)
                {
                    fineEdges.Add(new ModeRenderEdge(lastRow + j, lastRow + j + 1, strip.Id, IsStripBoundaryEdge: true));
                }
            }
        }

        var nodeFirstStripVertexOffset = new Dictionary<int, (int StripIndex, int LocalTransIndex)>(sectionMesh.Nodes.Count);
        for (int s = 0; s < stripCount; s++)
        {
            SectionStrip strip = sectionMesh.Strips[s];
            nodeFirstStripVertexOffset.TryAdd(strip.StartNodeId, (s, 0));
            nodeFirstStripVertexOffset.TryAdd(strip.EndNodeId, (s, transSegments));
        }

        int nodeStationStep = Math.Max(1, longSegments / 8);
        var stationIndices = new List<int> { 0 };
        for (int i = nodeStationStep; i < longSegments; i += nodeStationStep)
        {
            stationIndices.Add(i);
        }

        if (stationIndices[^1] != longSegments)
        {
            stationIndices.Add(longSegments);
        }

        var nodeMarkers = new List<ModeRenderNodeMarker>(sectionMesh.Nodes.Count * stationIndices.Count);
        foreach (SectionNode node in sectionMesh.Nodes)
        {
            if (!nodeFirstStripVertexOffset.TryGetValue(node.Id, out var mapping))
            {
                continue;
            }

            int stripBase = mapping.StripIndex * verticesPerStrip;
            foreach (int station in stationIndices)
            {
                int vIdx = stripBase + station * transStations + mapping.LocalTransIndex;
                bool isEnd = station == 0 || station == longSegments;
                nodeMarkers.Add(new ModeRenderNodeMarker(vIdx, node.Id, station, isEnd));
            }
        }

        var slices = new ModeRenderSliceContour[sampledMesh.CrossSectionSlices.Count];
        for (int sIdx = 0; sIdx < sampledMesh.CrossSectionSlices.Count; sIdx++)
        {
            SampledCrossSectionSlice srcSlice = sampledMesh.CrossSectionSlices[sIdx];
            int svCount = srcSlice.Vertices.Count;
            var sliceRef = new Vector3[svCount];
            var sliceNormDisp = new Vector3[svCount];
            var sliceEdges = new List<ModeRenderEdge>(stripCount * transSegments);

            for (int v = 0; v < svCount; v++)
            {
                SampledModeVertex sv = srcSlice.Vertices[v];
                sliceRef[v] = new Vector3((float)sv.ReferencePositionMm.XMm, (float)sv.ReferencePositionMm.YMm, (float)sv.ReferencePositionMm.ZMm);
                sliceNormDisp[v] = new Vector3(
                    (float)(sv.UnscaledDisplacement.X * invMaxMag),
                    (float)(sv.UnscaledDisplacement.Y * invMaxMag),
                    (float)(sv.UnscaledDisplacement.Z * invMaxMag));
            }

            for (int s = 0; s < stripCount; s++)
            {
                int row = s * transStations;
                int stripId = sectionMesh.Strips[s].Id;
                for (int j = 0; j < transSegments; j++)
                {
                    if (row + j + 1 < svCount)
                    {
                        sliceEdges.Add(new ModeRenderEdge(row + j, row + j + 1, stripId, IsStripBoundaryEdge: true));
                    }
                }
            }

            slices[sIdx] = new ModeRenderSliceContour(
                srcSlice.LongitudinalNormalizedXi,
                srcSlice.YPositionMm,
                sliceEdges.ToArray(),
                sliceRef,
                sliceNormDisp);
        }

        return new ModeRenderScene
        {
            Eigenpair = eigenpair,
            SelectionKey = eigenpair.Key,
            Provenance = eigenpair.Provenance,
            ClassificationStatus = classificationStatus,
            ClassificationNotice = classificationNotice,
            IsLongitudinalDisplayReversed = isReversed,
            DisplayedComponentGroup = displayedComponentGroup,
            SectionMesh = sectionMesh,
            SampledMesh = sampledMesh,
            ReferencePositions = refPositions,
            UnscaledDisplacements = unscaledDisp,
            NormalizedDisplacements = normalizedDisp,
            DisplacementMagnitudes = magnitudes,
            VertexLongitudinalXi = xiArray,
            VertexTransverseEta = etaArray,
            Triangles = triangles,
            StripMeshEdges = stripEdges.ToArray(),
            FineMeshEdges = fineEdges.ToArray(),
            UndeformedOverlayEdges = overlayEdges.ToArray(),
            SectionNodeMarkers = nodeMarkers.ToArray(),
            Strips = stripInfos,
            AnalyticalSlices = slices,
            MaxUnscaledDisplacement = maxMag,
            VisualReferenceAmplitudeMm = visualRefAmpMm,
            MemberLengthMm = (float)sampledMesh.LengthMm,
            CharacteristicSectionSizeMm = charSectionSize,
            BoundsMin = minPt,
            BoundsMax = maxPt,
            BoundsCenter = center,
            BoundingRadius = boundingRadius,
            LongitudinalStationCount = longStations,
            TransverseStationCount = transStations,
            RelativeModeShapeDisclaimer = sampledMesh.RelativeModeShapeDisclaimer
        };
    }

    private static int DetectTransverseStationCount(IReadOnlyList<SampledModeVertex> vertices, int verticesPerStrip)
    {
        double firstXi = vertices[0].LongitudinalNormalizedXi;
        int count = 1;
        while (count < verticesPerStrip && Math.Abs(vertices[count].LongitudinalNormalizedXi - firstXi) <= 1e-12)
        {
            count++;
        }

        return count;
    }
}
