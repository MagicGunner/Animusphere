using Animusphere.Cufsm.Contracts;

namespace Animusphere.Desktop.Bootstrap;

// Passed only by the isolated qualification host. Ordinary service and refinement calls use signed limits.
internal sealed record K2R32Qualification(Action<double, LengthAnalysisPointResult?, long?, long?> Record);
