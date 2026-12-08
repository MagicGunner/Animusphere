using System.Security.Cryptography;
using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;

namespace Animusphere.Desktop.Workspace;

public static class InternalFsmPublication
{
    /// <summary>Call on the workspace/UI thread after awaiting the internal service.</summary>
    public static OperationResult<WorkspaceResultDescriptor> TryPublishInternalResult(this IActiveProjectWorkspace workspace,
        WorkspaceAsyncToken token, AnalysisInput input, AnalysisExecutionResponse response)
    {
        OperationResult<WorkspaceResultDescriptor>? outcome = null;
        bool current = workspace.TryCommitAsyncResult(token, () =>
        {
            var snapshot = workspace.CurrentSnapshot;
            if (workspace.IsReadOnlyReference || !response.IsSuccess || response.SourceKind != ResultSourceKind.Autonomous ||
                !HasPublishableOutcomes(response) ||
                response.Result is not { ExecutionStatus: ExecutionStatus.Completed } result ||
                input.InputHash is null || input.Mesh.ContentHash is null || result.CaseId != input.CaseId ||
                snapshot.CurrentInputHash != input.InputHash || snapshot.CurrentMeshHash != input.Mesh.ContentHash ||
                result.Manifest.InputHash != input.InputHash || result.Manifest.MeshHash != input.Mesh.ContentHash ||
                (result.SignatureScan is not null && !SignatureScanPlanner.Matches(result, input.SignatureSweep?.HalfWavelengthsMm)))
            {
                outcome = OperationResult<WorkspaceResultDescriptor>.Failed([Diagnostic.Create("K2.PublicationRejected",
                    DiagnosticSeverity.Error, AnalysisStage.EigenSolve, "Current input and certified autonomous result must match.")]);
                return;
            }
            string digest = ComputeResultDigest(result);
            var provenance = new ResultProvenanceDescriptor(ResultSourceKind.Autonomous, result.Manifest.EvidenceId!,
                result.CaseId, digest, "N, mm, MPa", isReadOnlyReference: false, upstreamCommit: result.Manifest.PinnedUpstreamCommit);
            var descriptor = new WorkspaceResultDescriptor(result.Manifest.EvidenceId!, provenance, token.EditVersion,
                ResultStalenessState.Current, ModeClassificationStatus.Unclassified, "K2 ordinary FSM; classification not evaluated.",
                boundInputHash: input.InputHash, boundMeshHash: input.Mesh.ContentHash, resultSectionMesh: input.Mesh, analysisResult: result);
            outcome = workspace.AttachResultForCurrentProject(descriptor);
        }, out var stale);
        return current ? outcome! : OperationResult<WorkspaceResultDescriptor>.Failed([stale!]);
    }

    internal static bool MatchesSavedIdentity(WorkspaceResultDescriptor stored, string? inputHash, string? meshHash) =>
        stored.Provenance.SourceKind == ResultSourceKind.Autonomous &&
        stored.AnalysisResult is { ExecutionStatus: ExecutionStatus.Completed } result &&
        inputHash is not null && meshHash is not null &&
        stored.BoundInputHash == inputHash && stored.BoundMeshHash == meshHash &&
        result.Manifest.InputHash == inputHash && result.Manifest.MeshHash == meshHash &&
        stored.ResultSectionMesh?.ContentHash == meshHash &&
        stored.ResultId == result.Manifest.EvidenceId &&
        stored.Provenance.DatasetId == result.Manifest.EvidenceId &&
        stored.Provenance.ModelId == result.CaseId &&
        (result.SignatureScan is null || SignatureScanPlanner.Matches(result)) &&
        stored.Provenance.ResultDigestSha256 == ComputeResultDigest(result);

    internal static bool HasPointwiseMetadata(AnalysisResult result) =>
        result.FixedStress is not null || result.Points.Any(p => p.BucklingStatus is not null);

    internal static bool HasPublishableOutcomes(AnalysisExecutionResponse response)
    {
        if (response.Result is not { Points.Count: > 0 } result)
            return false;

        if (!HasPointwiseMetadata(result))
            return response.CapabilitySnapshot.CertificationStatus == VerificationStatus.Passed;

        return (response.HasPointwiseOutcomes || response.CapabilitySnapshot.CertificationStatus == VerificationStatus.Passed)
            && result.Points.All(p => p.BucklingStatus switch
            {
                FsmBucklingPointStatus.CertifiedModes => p.Modes.Count > 0,
                FsmBucklingPointStatus.InitialCritical or FsmBucklingPointStatus.InitialUnstable
                    or FsmBucklingPointStatus.InitialIndeterminate or FsmBucklingPointStatus.NoPositiveRoot
                    or FsmBucklingPointStatus.Uncertified => p.Modes.Count == 0,
                _ => false
            });
    }

    private static string ComputeResultDigest(AnalysisResult result)
    {
        if (HasPointwiseMetadata(result))
        {
            var scopedIdentity = new
            {
                schema = "K2.Pointwise.1",
                result.Manifest.InputHash,
                result.Manifest.MeshHash,
                result.Manifest.SolverBackendVersion,
                result.Manifest.EvidenceId,
                result.ReferenceStress,
                result.FixedStress,
                points = result.Points.Select(p => new
                {
                    p.LengthKind, p.LengthMm, p.EndCondition, p.LongitudinalTerms, p.BucklingStatus,
                    p.ValidPositiveRootCount, p.RequestedModeCount, p.MissingRootCount, p.Diagnostics,
                    modes = p.Modes.Select(m => new
                    {
                        m.ModeIndex, m.ClusterId, m.LoadFactorLambda, m.CriticalAxialForceN,
                        m.CriticalMomentXMxNmm, m.CriticalMomentZMzNmm, m.NormalizedResidual, m.RawEigenvector
                    })
                })
            };
            // Qualification scope affects the permitted interval and is therefore part of its identity.
            if (result.SignatureScan is { } qualifiedScan && K2R32ProductCases.IsQualification(result))
                return Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
                    new { result = scopedIdentity, scan = qualifiedScan, scope = result.Manifest.ApplicableScope })));

            byte[] identityBytes = result.SignatureScan is { } scan
                ? JsonSerializer.SerializeToUtf8Bytes(new { result = scopedIdentity, scan })
                : JsonSerializer.SerializeToUtf8Bytes(scopedIdentity);
            return Convert.ToHexStringLower(SHA256.HashData(identityBytes));
        }

        // The mesh hash fixes node order and geometry; the signature specification fixes the m=1 DOF layout.
        var identity = new { result.Manifest.InputHash, result.Manifest.MeshHash, result.Manifest.SolverBackendVersion,
            points = result.Points.Select(p => new { p.LengthKind, p.LengthMm,
                modes = p.Modes.Select(m => new { m.ModeIndex, m.ClusterId, m.LoadFactorLambda, m.CriticalAxialForceN,
                    m.NormalizedResidual, m.RawEigenvector }) }) };
        return Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(identity)));
    }
}
