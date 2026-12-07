using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.ReferenceData;

/// <summary>
/// Single-read in-memory byte bundle for the four required files of <c>official_batchcufsm5</c>.
/// Both trusted SHA-256 verification and JSON/binary decoding operate on these exact same bytes.
/// </summary>
public sealed record FrozenReferenceByteBundle(
    byte[] MetadataJsonBytes,
    byte[] CurveJsonBytes,
    byte[] ShapesMetaJsonBytes,
    byte[] ShapesBinBytes)
{
    public FrozenReferenceFileDigest[] ComputeFileDigests() =>
    [
        new(TrustedFrozenManifestCatalog.MetadataFileName, MetadataJsonBytes.LongLength, TrustedFrozenManifestCatalog.ComputeSha256Hex(MetadataJsonBytes)),
        new(TrustedFrozenManifestCatalog.CurveFileName, CurveJsonBytes.LongLength, TrustedFrozenManifestCatalog.ComputeSha256Hex(CurveJsonBytes)),
        new(TrustedFrozenManifestCatalog.ShapesMetaFileName, ShapesMetaJsonBytes.LongLength, TrustedFrozenManifestCatalog.ComputeSha256Hex(ShapesMetaJsonBytes)),
        new(TrustedFrozenManifestCatalog.ShapesBinFileName, ShapesBinBytes.LongLength, TrustedFrozenManifestCatalog.ComputeSha256Hex(ShapesBinBytes))
    ];
}

public sealed record FrozenReferenceFileDigest(
    string FileName,
    long ByteLength,
    string Sha256Hex);

public sealed record FrozenReferenceMaterialSummary(
    int UpstreamMaterialId,
    double ExKsi,
    double EyKsi,
    double NuX,
    double NuY,
    double GKsi,
    MaterialDefinition CanonicalMaterial);

public sealed record FrozenReferenceProbeSummary(
    string ProbeDirectory,
    int LengthIndex1Based,
    double HalfWavelengthIn,
    double HalfWavelengthMm,
    double Mode1LoadFactor);

/// <summary>
/// Immutable, verified frozen reference dataset cached by <see cref="OfficialFrozenReferenceDataPort"/>.
/// Serves both curve views (via <see cref="AnalysisResult"/>) and 3D views (via <see cref="IReferenceDataPort.TryResolveEigenpair"/>)
/// from the exact same verified data without attaching to the user's editable model.
/// </summary>
public sealed record VerifiedFrozenReferenceDataset(
    string ResultId,
    string DisplayName,
    string SourceDirectoryPath,
    ResultProvenanceDescriptor Provenance,
    SectionMesh SectionMesh,
    DofMap DofMap,
    FrozenReferenceMaterialSummary Material,
    ReferenceStressResult ReferenceStress,
    AnalysisResult AnalysisResult,
    WorkspaceResultDescriptor ResultDescriptor,
    IReadOnlyList<FrozenReferenceFileDigest> FileDigests,
    IReadOnlyList<FrozenReferenceProbeSummary> ProbeSummaries,
    IReadOnlyList<double> HalfWavelengthsIn,
    IReadOnlyList<double> HalfWavelengthsMm,
    int DofCount,
    int ModeCount,
    int LengthCount,
    int LocalMinLengthIndex1Based,
    double LocalMinHalfWavelengthMm,
    double LocalMinLambda,
    int DistortionalMinLengthIndex1Based,
    double DistortionalMinHalfWavelengthMm,
    double DistortionalMinLambda);

/// <summary>
/// Read-only inspection interface exposing verified frozen reference details to the Reference Inspector UI
/// without leaking mutable buffers or bypassing <see cref="IReferenceDataPort"/>.
/// </summary>
public interface IOfficialFrozenReferenceReader : IReferenceDataPort
{
    string? DefaultOfficialFixtureDirectory { get; }
    bool TryGetVerifiedDataset(string resultId, out VerifiedFrozenReferenceDataset? dataset);
}
