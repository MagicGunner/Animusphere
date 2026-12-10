using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;

namespace Animusphere.Desktop.Workspace;

/// <summary>
/// Prepares normalized K2 loading and actual nodal reference stresses before a run.
/// Implemented by the same internal service that admits and executes the frozen input.
/// </summary>
public interface IInternalFsmLoadingPreviewService
{
    OperationResult<FsmLoadingPreview> PrepareLoading(SectionMesh mesh, FsmLoadingRequest request);
}
