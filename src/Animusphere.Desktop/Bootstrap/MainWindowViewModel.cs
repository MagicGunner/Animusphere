using Animusphere.Cufsm.Engineering;

namespace Animusphere.Desktop.Bootstrap;

public sealed class MainWindowViewModel
{
    public string WindowTitle => "Animusphere · CUFSM Elastic Buckling (Bootstrap)";

    public string ContractSchemaVersion => ContractMetadata.ContractSchemaVersion;

    public string PinnedUpstreamCommit => ContractMetadata.PinnedUpstreamCommit;

    public string InternalUnitsSummary => "Internal canonical units: mm, N, MPa (N/mm²), N·mm, rad";

    public string DefaultSteelSummary =>
        $"Default isotropic steel: E = {ContractMetadata.DefaultSteelYoungsModulusMpa:F0} MPa, ν = {ContractMetadata.DefaultSteelPoissonsRatio:F2}";

    public string CoordinateSummary =>
        "Cross-section (x, z), longitudinal axis y (view -y → +y: +x right, +z up); compression positive; S-C has y=0 S, y=L C.";

    public string ImplementationBoundaryNote =>
        "Task B skeleton active: core contracts and desktop bootstrap only. CUFSM solver (Tasks D–L) and 3D rendering (Task V/M) are not implemented yet.";
}
