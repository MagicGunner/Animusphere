using Animusphere.Cufsm.Engineering;

namespace Animusphere.Cufsm.Contracts;

public enum ResultStalenessState
{
    Current = 0,
    StaleRequiresRecompute = 1
}

/// <summary>
/// Binary layout metadata for lossless IEEE-754 little-endian double eigenvector storage
/// inside versioned project packages (Task I).
/// </summary>
public sealed record EigenvectorBinaryDescriptor(
    string EntryPath,
    int TotalDofCount,
    int ModeCount,
    bool IsLittleEndian,
    string ElementType,
    string LayoutDescription,
    string ContentSha256);

/// <summary>
/// Versioned project package manifest contract shared between core results and desktop persistence/export (Task I).
/// Animusphere.Cufsm defines only the immutable metadata schema and performs no file I/O.
/// </summary>
public sealed record ProjectPackageManifest(
    string PackageSchemaVersion,
    string ContractSchemaVersion,
    string CreatedByVersion,
    string PinnedUpstreamCommit,
    DateTimeOffset CreatedUtc,
    string InputSnapshotSha256,
    ResultStalenessState StalenessState,
    ExecutionStatus ExecutionStatus,
    ConvergenceStatus ConvergenceStatus,
    VerificationStatus AlgorithmBenchmarkStatus,
    VerificationStatus EngineeringAcceptanceStatus,
    IReadOnlyList<EigenvectorBinaryDescriptor> EigenvectorEntries,
    string? Notes = null);
