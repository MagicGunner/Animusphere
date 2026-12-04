namespace Animusphere.Cufsm.Engineering;

/// <summary>
/// Frozen baseline metadata for the Animusphere CUFSM v1 contract and pinned upstream reference.
/// </summary>
public static class ContractMetadata
{
    public const string ContractSchemaVersion = "1.0.0";
    public const string ProjectPackageSchemaVersion = "1.0.0";

    public const string PinnedUpstreamRepository = "https://github.com/thinwalled/cufsm-git";
    public const string PinnedUpstreamCommit = "ab449cef8d05bb489df591d2e5b4e74571a793f5";
    public const string PinnedUpstreamTagDescription = "v5.70-13-gab449ce";

    public const double DefaultSteelYoungsModulusMpa = 210_000.0;
    public const double DefaultSteelPoissonsRatio = 0.3;

    /// <summary>
    /// Preliminary relative tolerance upper bound (0.1%) for valid elastic buckling roots
    /// against MATLAB under identical discretization.
    /// </summary>
    public const double DefaultBenchmarkRelativeTolerance = 0.001;

    /// <summary>
    /// Elastic buckling analysis does not emit structural design code capacity checks.
    /// </summary>
    public const string DesignCodeStandardNotApplicable = "NotApplicable";

    public const string RelativeModeShapeDisclaimer =
        "Relative buckling mode shape (unscaled); do not interpret as physical displacement amplitude.";
}
