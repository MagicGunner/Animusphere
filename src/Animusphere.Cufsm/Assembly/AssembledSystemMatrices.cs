using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Elements;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Loading;
using Animusphere.Cufsm.Longitudinal;

namespace Animusphere.Cufsm.MatrixAssembly;

/// <summary>
/// Constraint-reduced system matrices <c>Kff = R^T * K * R</c> and <c>Kgff = R^T * Kg * R</c>
/// produced from global finite strip matrices and a <see cref="DofReductionMap"/>.
/// </summary>
public sealed record ReducedSystemMatrices(
    DofReductionMap ReductionMap,
    DenseMatrixBuffer ReducedElasticStiffness,
    DenseMatrixBuffer ReducedGeometricStiffness,
    MatrixSymmetryMetrics ReducedElasticSymmetry,
    MatrixSymmetryMetrics ReducedGeometricSymmetry,
    IReadOnlyList<Diagnostic> Diagnostics);

/// <summary>
/// Complete output of global finite strip assembly and v1 constraint reduction for one section mesh,
/// reference stress state, and longitudinal expansion specification.
/// Does NOT perform eigenvalue solving (owned by downstream orchestration once a solver backend is approved).
/// </summary>
public sealed record AssembledSystemMatrices(
    string SectionId,
    string? MeshContentHash,
    LongitudinalExpansionSpec Expansion,
    DofMap DofMap,
    ReferenceStressResult? ReferenceStress,
    IReadOnlyList<StripEndTraction> StripEndTractions,
    DenseMatrixBuffer GlobalElasticStiffness,
    DenseMatrixBuffer GlobalGeometricStiffness,
    MatrixSymmetryMetrics GlobalElasticSymmetry,
    MatrixSymmetryMetrics GlobalGeometricSymmetry,
    ReducedSystemMatrices ReducedSystem,
    string MethodVersion,
    string UpstreamReference,
    IReadOnlyList<Diagnostic> Diagnostics);
