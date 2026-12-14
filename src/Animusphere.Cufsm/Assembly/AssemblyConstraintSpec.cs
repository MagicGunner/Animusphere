using Animusphere.Cufsm.Contracts;

namespace Animusphere.Cufsm.MatrixAssembly;

/// <summary>
/// Explicit constraint and assembly options for v1 finite strip matrix assembly and reduction.
/// <para>
/// Supported in v1:
/// <list type="bullet">
/// <item><description>Longitudinal end conditions: S-S, C-C, S-C (enforced by <see cref="Animusphere.Cufsm.Longitudinal.LongitudinalExpansionSpec"/>).</description></item>
/// <item><description>Internal nodal DOF fixities declared via <see cref="SectionNode.DofFlags"/>.</description></item>
/// </list>
/// Out-of-scope constraints (springs, master-slave multi-point constraints, modal cFSM/fcFSM constraints,
/// or any unrecognized constraint declarations) are explicitly rejected and never silently ignored.
/// </para>
/// </summary>
public sealed record AssemblyConstraintSpec
{
    public AssemblyConstraintSpec(
        bool hasExternalSprings = false,
        bool hasMasterSlaveConstraints = false,
        bool hasModalConstraints = false,
        IReadOnlyList<string>? unrecognizedConstraintNames = null,
        MatrixStorageOrder storageOrder = MatrixStorageOrder.ColumnMajor,
        bool emitElementDebugSnapshots = false,
        string? caseIdForDebugSnapshots = null)
    {
        if (!Enum.IsDefined(storageOrder))
        {
            throw new ArgumentOutOfRangeException(nameof(storageOrder), storageOrder, "Unknown matrix storage order.");
        }

        HasExternalSprings = hasExternalSprings;
        HasMasterSlaveConstraints = hasMasterSlaveConstraints;
        HasModalConstraints = hasModalConstraints;
        UnrecognizedConstraintNames = unrecognizedConstraintNames is null
            ? Array.Empty<string>()
            : Array.AsReadOnly(unrecognizedConstraintNames.ToArray());
        StorageOrder = storageOrder;
        EmitElementDebugSnapshots = emitElementDebugSnapshots;
        CaseIdForDebugSnapshots = caseIdForDebugSnapshots;
    }

    // The qualified ST170 single-term path assembles the reciprocal element energy in pairs.
    public static AssemblyConstraintSpec St170SingleTerm { get; } = new() { PairSingleTermEnergy = true };
    // Reciprocal element energy for the variable and preload matrices of
    // an open S-S bending path. Keep a distinct method ID for replay.
    public static AssemblyConstraintSpec OpenBendingSingleTerm { get; } = new() { PairSingleTermEnergy = true, OpenBending = true };
    internal bool OpenBending { get; private init; }
    internal static AssemblyConstraintSpec PhysicalMemberEnergy { get; } = new() { PairMemberTerms = true };
    internal bool PairMemberTerms { get; private init; }
    internal bool PairSingleTermEnergy { get; init; }

    public bool HasExternalSprings { get; }
    public bool HasMasterSlaveConstraints { get; }
    public bool HasModalConstraints { get; }
    public IReadOnlyList<string> UnrecognizedConstraintNames { get; }
    public MatrixStorageOrder StorageOrder { get; }
    public bool EmitElementDebugSnapshots { get; }
    public string? CaseIdForDebugSnapshots { get; }

    public bool HasUnsupportedConstraints =>
        HasExternalSprings ||
        HasMasterSlaveConstraints ||
        HasModalConstraints ||
        UnrecognizedConstraintNames.Count > 0;

    /// <summary>Default v1 specification: nodal fixities from <see cref="SectionNode.DofFlags"/> only, column-major storage.</summary>
    public static AssemblyConstraintSpec V1Default { get; } = new();
}
