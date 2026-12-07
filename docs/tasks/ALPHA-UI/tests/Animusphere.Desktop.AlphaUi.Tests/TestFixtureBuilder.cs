using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.AlphaUi.Tests;

internal static class TestFixtureBuilder
{
    public static SectionMesh CreateSimpleTestMesh()
    {
        MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel();
        var st170 = RoundedCornerSquareTubeParameters.CreateStandardSt170(40, steel.Id, 4, 4);
        var section = SectionDefinition.FromPreset("sec-test", "ST170x170x4.0", st170);
        return SectionMeshBuilder.BuildMesh(section).Value!;
    }

    public static RunManifest CreateManifest(string inputHash, string meshHash) => new(
        SchemaVersion: ContractMetadata.ContractSchemaVersion,
        InputHash: inputHash,
        MeshHash: meshHash,
        CoreVersion: "0.2.0-alpha.2-test",
        CoreCommit: "test-commit",
        PinnedUpstreamCommit: ContractMetadata.PinnedUpstreamCommit,
        MethodVersion: "test",
        ToleranceVersion: "draft-v1",
        RuntimePlatform: "test-platform",
        ProcessArchitecture: "X64",
        SolverBackendName: "ReferenceTestAdapter",
        SolverBackendVersion: "1.0",
        ThreadCount: 1,
        EvidenceId: "EV-TEST",
        ApplicableScope: "Unit test fixture only");

    public static BucklingMode CreateMode(DofMap dofMap, int modeIndex, double lambda, int clusterId = 0, double eigenvectorSeed = 1.0)
    {
        double[] vec = new double[dofMap.TotalDofCount];
        for (int i = 0; i < vec.Length; i++)
        {
            vec[i] = eigenvectorSeed + (i + 1) * 0.01 * modeIndex;
        }

        return new BucklingMode(
            modeIndex: modeIndex,
            loadFactorLambda: lambda,
            criticalAxialForceN: 0.0,
            criticalMomentXMxNmm: lambda * 1_000_000.0,
            criticalMomentZMzNmm: 0.0,
            rawEigenvector: vec,
            dofMap: dofMap,
            normalizationRule: ModeNormalizationRule.MaxAbsoluteComponentUnit,
            preNormalizationScale: 1.0,
            normalizedResidual: 1e-12,
            clusterId: clusterId,
            classification: ModeClassificationResult.CreateUnclassified("Unclassified in Alpha 2."));
    }

    public static AnalysisResult CreateMinimalAnalysisResult(string caseId, string inputHash, SectionMesh mesh)
    {
        var dofMap = DofMap.Create(mesh.Nodes.Select(n => n.Id).ToArray(), [1]);
        var points = new List<LengthAnalysisPointResult>();
        double[] lengths = [50, 100, 200, 400, 800];
        double[] lambdas = [4.0, 2.5, 1.8, 2.4, 3.5];
        for (int i = 0; i < lengths.Length; i++)
        {
            BucklingMode m1 = CreateMode(dofMap, 1, lambdas[i], clusterId: 0, eigenvectorSeed: 10 + i);
            BucklingMode m2 = CreateMode(dofMap, 2, lambdas[i] * 1.4, clusterId: 0, eigenvectorSeed: 20 + i);
            points.Add(new LengthAnalysisPointResult(
                LengthParameterKind.HalfWavelength,
                lengths[i],
                EndConditionKind.SimplySupported,
                [1],
                [m1, m2],
                RequestedModeCount: 2,
                ValidPositiveRootCount: 2,
                MissingRootCount: 0,
                Diagnostics: []));
        }

        return new AnalysisResult(
            CaseId: caseId,
            CaseOrigin: CaseOriginKind.Official,
            AnalysisType: AnalysisType.SignatureCurve,
            ExecutionStatus: ExecutionStatus.Completed,
            ConvergenceStatus: ConvergenceStatus.Converged,
            AlgorithmBenchmarkStatus: VerificationStatus.NotRun,
            EngineeringAcceptanceStatus: VerificationStatus.NotRun,
            Manifest: CreateManifest(inputHash, mesh.ContentHash ?? "mesh-hash"),
            ReferenceStress: null,
            Points: points,
            Diagnostics: []);
    }

    public static string LocateRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Animusphere.slnx")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("Could not locate Animusphere.slnx above test binary.");
    }
}

/// <summary>
/// Read-only test adapter implementing <see cref="IReferenceDataPort"/> for verifying ALPHA-UI
/// against the frozen <c>benchmarks/fixtures/official_batchcufsm5</c> dataset (100x10, 76 DOF/column).
/// Production reference loading and manifest verification belong strictly to ALPHA-REF.
/// </summary>
internal sealed class TestOfficialFrozenReferencePort : IReferenceDataPort
{
    public bool IsAvailable => true;
    public string ModuleId => "ALPHA-REF-TEST-STUB";
    public string UnavailableReasonKey => "workspace.module.reference.unavailable";

    public Task<OperationResult<LoadedReferenceDataset>> ImportFrozenReferenceAsync(
        string directoryPath,
        CancellationToken cancellationToken = default)
    {
        string curvePath = Path.Combine(directoryPath, "curve.json");
        string metaPath = Path.Combine(directoryPath, "metadata.json");
        string shapesPath = Path.Combine(directoryPath, "shapes.bin");

        using JsonDocument curveDoc = JsonDocument.Parse(File.ReadAllText(curvePath));
        using JsonDocument metaDoc = JsonDocument.Parse(File.ReadAllText(metaPath));
        byte[] shapesBytes = File.ReadAllBytes(shapesPath);

        // Build 19-node C-section mesh in mm (in * 25.4) from metadata.json
        var nodes = new List<SectionNode>();
        foreach (JsonElement row in metaDoc.RootElement.GetProperty("nodeBeforeStripmain").EnumerateArray())
        {
            int id = row[0].GetInt32();
            double xMm = row[1].GetDouble() * 25.4;
            double zMm = row[2].GetDouble() * 25.4;
            nodes.Add(new SectionNode(id, xMm, zMm));
        }

        var strips = new List<SectionStrip>();
        foreach (JsonElement row in metaDoc.RootElement.GetProperty("elemAfterDoubler").EnumerateArray())
        {
            int id = row[0].GetInt32();
            int n1 = row[1].GetInt32();
            int n2 = row[2].GetInt32();
            double tMm = row[3].GetDouble() * 25.4;
            strips.Add(new SectionStrip(id, n1, n2, tMm, "mat-official-100", $"strip-{id}", SectionRegionKind.Flat));
        }

        var mesh = new SectionMesh(
            sectionId: "mesh-official-batchcufsm5",
            sourceKind: SectionGeometrySourceKind.CustomManualMesh,
            topologyKind: SectionTopologyKind.Open,
            nodes: nodes,
            strips: strips,
            contentHash: Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(metaPath))).ToLowerInvariant());

        var dofMap = DofMap.Create(mesh.Nodes.Select(n => n.Id).ToArray(), [1]);
        if (dofMap.TotalDofCount != 76)
        {
            throw new InvalidOperationException($"Expected 76 DOFs, got {dofMap.TotalDofCount}.");
        }

        double[] halfWavelengthsIn = curveDoc.RootElement.GetProperty("halfWavelengths")
            .EnumerateArray().Select(e => e.GetDouble()).ToArray();
        JsonElement loadFactorsRoot = curveDoc.RootElement.GetProperty("loadFactors");

        var points = new List<LengthAnalysisPointResult>(halfWavelengthsIn.Length);
        for (int l = 0; l < halfWavelengthsIn.Length; l++)
        {
            double lengthMm = halfWavelengthsIn[l] * 25.4;
            double[] lambdas = loadFactorsRoot[l].EnumerateArray().Select(e => e.GetDouble()).ToArray();
            var modes = new List<BucklingMode>(lambdas.Length);
            for (int m = 0; m < lambdas.Length; m++)
            {
                double[] vec = new double[76];
                for (int d = 0; d < 76; d++)
                {
                    int offset = 8 * (d + 76 * (m + 10 * l));
                    double raw = BinaryPrimitives.ReadDoubleLittleEndian(shapesBytes.AsSpan(offset, 8));
                    // ADR-0008: translations scale in->mm by 25.4, rotations (every 4th DOF in W,R half) stay dimensionless
                    bool isRotation = d >= 38 && ((d - 38) % 2 == 1);
                    vec[d] = isRotation ? raw : raw * 25.4;
                }

                modes.Add(new BucklingMode(
                    modeIndex: m + 1,
                    loadFactorLambda: lambdas[m],
                    criticalAxialForceN: 0.0,
                    criticalMomentXMxNmm: 0.0,
                    criticalMomentZMzNmm: 0.0,
                    rawEigenvector: vec,
                    dofMap: dofMap,
                    normalizationRule: ModeNormalizationRule.MaxAbsoluteComponentUnit,
                    preNormalizationScale: 1.0,
                    normalizedResidual: 0.0,
                    clusterId: 0, // official_batchcufsm5 has no cluster info -> 0 => explicitly null in ModeSelectionKey
                    classification: ModeClassificationResult.CreateUnclassified("Official frozen reference does not include mode classification.")));
            }

            points.Add(new LengthAnalysisPointResult(
                LengthParameterKind.HalfWavelength,
                lengthMm,
                EndConditionKind.SimplySupported,
                [1],
                modes,
                RequestedModeCount: 10,
                ValidPositiveRootCount: modes.Count,
                MissingRootCount: 0,
                Diagnostics: []));
        }

        string digest = Convert.ToHexString(SHA256.HashData(shapesBytes)).ToLowerInvariant();
        var analysisResult = new AnalysisResult(
            CaseId: "official_batchcufsm5",
            CaseOrigin: CaseOriginKind.Official,
            AnalysisType: AnalysisType.SignatureCurve,
            ExecutionStatus: ExecutionStatus.Completed,
            ConvergenceStatus: ConvergenceStatus.Converged,
            AlgorithmBenchmarkStatus: VerificationStatus.NotRun,
            EngineeringAcceptanceStatus: VerificationStatus.NotRun,
            Manifest: TestFixtureBuilder.CreateManifest("official-frozen-input", mesh.ContentHash!),
            ReferenceStress: null,
            Points: points,
            Diagnostics: []);

        var provenance = new ResultProvenanceDescriptor(
            sourceKind: ResultSourceKind.FrozenMatlab,
            datasetId: "official_batchcufsm5",
            modelId: "cufsm5-lipped-channel-19node",
            resultDigestSha256: digest,
            unitsSummary: "Length: mm (converted from in x 25.4); Load factor lambda: dimensionless",
            isReadOnlyReference: true,
            isSyntheticDevelopmentOnly: false,
            isVerifiedTrustedManifest: true,
            sourcePathOrManifestId: "benchmarks/fixtures/manifest.json",
            upstreamCommit: ContractMetadata.PinnedUpstreamCommit);

        var descriptor = new WorkspaceResultDescriptor(
            resultId: "ref-official-batchcufsm5",
            provenance: provenance,
            boundProjectVersion: 1,
            stalenessState: ResultStalenessState.Current,
            summaryClassificationStatus: ModeClassificationStatus.Unclassified,
            classificationNotice: "Unclassified: official_batchcufsm5 provides raw buckling eigenvalues/eigenvectors only; never eligible for design-code input.",
            isEligibleForDesignCodeInput: false,
            resultSectionMesh: mesh,
            analysisResult: analysisResult,
            lengthCount: 100,
            modeCountPerLength: 10);

        return Task.FromResult(OperationResult<LoadedReferenceDataset>.Succeeded(
            new LoadedReferenceDataset(
                DisplayName: "official_batchcufsm5 (Frozen MATLAB)",
                SourceDirectoryPath: directoryPath,
                ResultDescriptor: descriptor,
                ReferenceModelDraft: null,
                Diagnostics: [])));
    }

    public OperationResult<ResolvedEigenpair> TryResolveEigenpair(
        WorkspaceResultDescriptor result,
        ModeSelectionKey key)
    {
        AnalysisResult? ar = result.AnalysisResult;
        SectionMesh? mesh = result.ResultSectionMesh;
        if (ar is null || mesh is null)
        {
            return OperationResult<ResolvedEigenpair>.Failed([
                Diagnostic.Create(WorkspaceDiagnosticCodes.SelectionMissingEigenvector, DiagnosticSeverity.Error, AnalysisStage.ModeReconstruction, "Missing backing data.")
            ]);
        }

        if (key.OriginalLengthIndex < 0 || key.OriginalLengthIndex >= ar.Points.Count)
        {
            return OperationResult<ResolvedEigenpair>.Failed([
                Diagnostic.Create(WorkspaceDiagnosticCodes.SelectionIndexOutOfRange, DiagnosticSeverity.Error, AnalysisStage.ModeReconstruction, "Length index out of range.")
            ]);
        }

        LengthAnalysisPointResult pt = ar.Points[key.OriginalLengthIndex];
        BucklingMode? mode = pt.Modes.FirstOrDefault(m => m.ModeIndex == key.OriginalModeNumber);
        if (mode is null)
        {
            return OperationResult<ResolvedEigenpair>.Failed([
                Diagnostic.Create(WorkspaceDiagnosticCodes.SelectionMissingEigenvector, DiagnosticSeverity.Error, AnalysisStage.ModeReconstruction, "Mode missing.")
            ]);
        }

        return OperationResult<ResolvedEigenpair>.Succeeded(new ResolvedEigenpair(
            key: key,
            provenance: result.Provenance,
            mesh: mesh,
            lengthKind: pt.LengthKind,
            lengthMm: pt.LengthMm,
            endCondition: pt.EndCondition,
            longitudinalTerms: pt.LongitudinalTerms,
            mode: mode,
            unitsNote: result.Provenance.UnitsSummary,
            clusterLimitationNote: "Frozen official fixture does not declare degenerate cluster IDs."));
    }
}
