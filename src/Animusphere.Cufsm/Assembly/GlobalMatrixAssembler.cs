using System.Globalization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Elements;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Loading;
using Animusphere.Cufsm.Longitudinal;

namespace Animusphere.Cufsm.MatrixAssembly;

/// <summary>
/// Scalar-path global finite strip stiffness (<c>K</c>), geometric stiffness (<c>Kg</c>), and v1
/// constraint reduction (<c>Kff</c>, <c>Kgff</c>) assembler supporting arbitrary open, closed single-loop,
/// multi-cell, and branched thin-walled midline meshes.
/// <para>
/// Upstream reference: <c>cufsm-git @ ab449cef8d05bb489df591d2e5b4e74571a793f5</c>,
/// <c>analysis/stripmain.m</c> (lines 164-325), <c>analysis/assemble.m</c>,
/// <c>analysis/constr_BCFlag.m</c>, and <c>analysis/cFSM/constr_user.m</c>.
/// </para>
/// <para>
/// Strictly adheres to Task J scope:
/// <list type="bullet">
/// <item><description>Retains A-01 lock: rejects <see cref="MomentAxisConvention.PrincipalAxes"/> loading.</description></item>
/// <item><description>Rejects out-of-scope constraints (springs, master-slave, modal cFSM/fcFSM, unrecognized) without silent ignoring.</description></item>
/// <item><description>Maps arbitrary external node IDs through <see cref="DofMap"/> and sparse longitudinal terms strictly through slot indices.</description></item>
/// <item><description>Does NOT invoke any experimental or production generalized eigensolver.</description></item>
/// </list>
/// </para>
/// </summary>
public static class GlobalMatrixAssembler
{
    public const string MethodVersion = "1.0.0";
    public const string PhysicalMemberMethodVersion = "1.2.0-member";
    public const string OpenBendingMethodVersion = "1.3.0-paired-ss";
    public const string St170MethodVersion = "1.1.0-st170";
    public const string UpstreamReference =
        "cufsm-git@ab449cef8d05bb489df591d2e5b4e74571a793f5 (analysis/stripmain.m:164-325, analysis/assemble.m, analysis/constr_BCFlag.m, analysis/cFSM/constr_user.m)";

    /// <summary>
    /// Resolves nodal reference stresses via <see cref="ReferenceStressBuilder"/> (enforcing A-01 principal-axis lock)
    /// and assembles global (<c>K</c>, <c>Kg</c>) and reduced (<c>Kff</c>, <c>Kgff</c>) matrices for a single-material mesh.
    /// </summary>
    public static OperationResult<AssembledSystemMatrices> Assemble(
        SectionMesh mesh,
        MaterialDefinition material,
        LoadingDefinition loading,
        LongitudinalExpansionSpec expansion,
        AssemblyConstraintSpec? constraintSpec = null,
        Action<DebugMatrixSnapshot>? debugSnapshotCallback = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(material);
        ArgumentNullException.ThrowIfNull(loading);
        ArgumentNullException.ThrowIfNull(expansion);

        var materials = new Dictionary<string, MaterialDefinition>(1, StringComparer.Ordinal)
        {
            [material.Id] = material
        };

        return Assemble(
            mesh,
            materials,
            loading,
            expansion,
            constraintSpec,
            debugSnapshotCallback,
            cancellationToken);
    }

    /// <summary>
    /// Resolves nodal reference stresses via <see cref="ReferenceStressBuilder"/> (enforcing A-01 principal-axis lock)
    /// and assembles global (<c>K</c>, <c>Kg</c>) and reduced (<c>Kff</c>, <c>Kgff</c>) matrices for a mesh with
    /// one or more materials indexed by <see cref="MaterialDefinition.Id"/>.
    /// </summary>
    public static OperationResult<AssembledSystemMatrices> Assemble(
        SectionMesh mesh,
        IReadOnlyDictionary<string, MaterialDefinition> materialsById,
        LoadingDefinition loading,
        LongitudinalExpansionSpec expansion,
        AssemblyConstraintSpec? constraintSpec = null,
        Action<DebugMatrixSnapshot>? debugSnapshotCallback = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(materialsById);
        ArgumentNullException.ThrowIfNull(loading);
        ArgumentNullException.ThrowIfNull(expansion);

        if (cancellationToken.IsCancellationRequested)
        {
            return CreateCancelled(mesh.SectionId);
        }

        // Enforce A-01 lock explicitly before any assembly work.
        if (loading.InputKind == LoadingInputKind.CentroidalResultants &&
            loading.CentroidalLoading is { AxisConvention: not MomentAxisConvention.CentroidalGeometricAxes } lockedInput)
        {
            return OperationResult<AssembledSystemMatrices>.Failed([
                Diagnostic.Create(
                    AssemblyDiagnosticCodes.PrincipalAxisLockedA01,
                    DiagnosticSeverity.Error,
                    AnalysisStage.Assembly,
                    $"Loading '{loading.Id}' requests MomentAxisConvention.{lockedInput.AxisConvention} (M11/M22), which remains locked pending A-01 approval (PrincipalAxisMomentStatus = {CoordinateSystemConvention.CanonicalCufsm.PrincipalAxisMomentStatus}).",
                    entityId: loading.Id)
            ]);
        }

        // CentroidalLoadingInput is strictly in canonical N / N*mm units; forbid mixing with unconverted upstream materials.
        if (loading.InputKind == LoadingInputKind.CentroidalResultants)
        {
            foreach (SectionStrip strip in mesh.Strips)
            {
                if (materialsById.TryGetValue(strip.MaterialId, out MaterialDefinition? mat) &&
                    mat.UnitSystem != UnitSystemId.CanonicalMillimeterNewtonMpa)
                {
                    return OperationResult<AssembledSystemMatrices>.Failed([
                        Diagnostic.Create(
                            AssemblyDiagnosticCodes.NonCanonicalMaterialForCentroidalLoading,
                            DiagnosticSeverity.Error,
                            AnalysisStage.Assembly,
                            $"Material '{mat.Id}' uses unit system '{mat.UnitSystem}', which cannot be combined with canonical (N, N*mm) centroidal loading '{loading.Id}'. Convert material constants to MPa or pass unit-consistent nodal stresses.",
                            entityId: mat.Id)
                    ]);
                }
            }
        }

        OperationResult<ReferenceStressResult> stressResult = ReferenceStressBuilder.BuildReferenceStress(
            mesh,
            loading,
            cancellationToken);

        if (stressResult.Status == ExecutionStatus.Cancelled)
        {
            return OperationResult<AssembledSystemMatrices>.Cancelled(stressResult.Diagnostics);
        }

        if (!stressResult.IsSuccess || stressResult.Value is null)
        {
            return OperationResult<AssembledSystemMatrices>.Failed(stressResult.Diagnostics);
        }

        return AssembleCore(
            mesh,
            materialsById,
            stressResult.Value.NodalStresses,
            stressResult.Value,
            stressResult.Diagnostics,
            expansion,
            constraintSpec ?? AssemblyConstraintSpec.V1Default,
            debugSnapshotCallback,
            cancellationToken);
    }

    /// <summary>
    /// Assembles global (<c>K</c>, <c>Kg</c>) and reduced (<c>Kff</c>, <c>Kgff</c>) matrices directly from
    /// explicit per-node longitudinal stresses (supporting both canonical MPa and unit-consistent upstream benchmarks).
    /// </summary>
    public static OperationResult<AssembledSystemMatrices> Assemble(
        SectionMesh mesh,
        MaterialDefinition material,
        IReadOnlyList<NodalStressEntry> nodalStresses,
        LongitudinalExpansionSpec expansion,
        AssemblyConstraintSpec? constraintSpec = null,
        Action<DebugMatrixSnapshot>? debugSnapshotCallback = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(material);
        ArgumentNullException.ThrowIfNull(nodalStresses);
        ArgumentNullException.ThrowIfNull(expansion);

        var materials = new Dictionary<string, MaterialDefinition>(1, StringComparer.Ordinal)
        {
            [material.Id] = material
        };

        return Assemble(
            mesh,
            materials,
            nodalStresses,
            expansion,
            constraintSpec,
            debugSnapshotCallback,
            cancellationToken);
    }

    /// <summary>
    /// Assembles global (<c>K</c>, <c>Kg</c>) and reduced (<c>Kff</c>, <c>Kgff</c>) matrices directly from
    /// explicit per-node longitudinal stresses for a mesh with one or more materials.
    /// </summary>
    public static OperationResult<AssembledSystemMatrices> Assemble(
        SectionMesh mesh,
        IReadOnlyDictionary<string, MaterialDefinition> materialsById,
        IReadOnlyList<NodalStressEntry> nodalStresses,
        LongitudinalExpansionSpec expansion,
        AssemblyConstraintSpec? constraintSpec = null,
        Action<DebugMatrixSnapshot>? debugSnapshotCallback = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(materialsById);
        ArgumentNullException.ThrowIfNull(nodalStresses);
        ArgumentNullException.ThrowIfNull(expansion);

        return AssembleCore(
            mesh,
            materialsById,
            nodalStresses,
            referenceStress: null,
            upstreamDiagnostics: [],
            expansion,
            constraintSpec ?? AssemblyConstraintSpec.V1Default,
            debugSnapshotCallback,
            cancellationToken);
    }

    /// <summary>
    /// Applies v1 nodal-fixity constraint reduction <c>Kff = R^T * K * R</c> and <c>Kgff = R^T * Kg * R</c>
    /// to assembled global matrices.
    /// </summary>
    public static OperationResult<ReducedSystemMatrices> Reduce(
        DenseMatrixBuffer globalElasticStiffness,
        DenseMatrixBuffer globalGeometricStiffness,
        DofReductionMap reductionMap,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(globalElasticStiffness);
        ArgumentNullException.ThrowIfNull(globalGeometricStiffness);
        ArgumentNullException.ThrowIfNull(reductionMap);

        if (cancellationToken.IsCancellationRequested)
        {
            return OperationResult<ReducedSystemMatrices>.Cancelled([
                Diagnostic.Create(
                    AssemblyDiagnosticCodes.Cancelled,
                    DiagnosticSeverity.Info,
                    AnalysisStage.Reduction,
                    "Matrix reduction was cancelled.")
            ]);
        }

        int nFull = reductionMap.TotalDofCount;
        if (!globalElasticStiffness.IsSquare || globalElasticStiffness.RowCount != nFull)
        {
            throw new ArgumentException(
                $"Global elastic stiffness dimensions ({globalElasticStiffness.RowCount} x {globalElasticStiffness.ColumnCount}) must match DofReductionMap.TotalDofCount ({nFull}).",
                nameof(globalElasticStiffness));
        }

        if (!globalGeometricStiffness.IsSquare || globalGeometricStiffness.RowCount != nFull)
        {
            throw new ArgumentException(
                $"Global geometric stiffness dimensions ({globalGeometricStiffness.RowCount} x {globalGeometricStiffness.ColumnCount}) must match DofReductionMap.TotalDofCount ({nFull}).",
                nameof(globalGeometricStiffness));
        }

        if (reductionMap.FreeDofCount == 0)
        {
            return OperationResult<ReducedSystemMatrices>.Failed([
                Diagnostic.Create(
                    AssemblyDiagnosticCodes.NoFreeDofs,
                    DiagnosticSeverity.Error,
                    AnalysisStage.Reduction,
                    $"All {nFull} global DOFs are constrained; no free DOFs remain after nodal fixity reduction.")
            ]);
        }

        if (reductionMap.IsIdentity)
        {
            var identityResult = new ReducedSystemMatrices(
                ReductionMap: reductionMap,
                ReducedElasticStiffness: globalElasticStiffness,
                ReducedGeometricStiffness: globalGeometricStiffness,
                ReducedElasticSymmetry: globalElasticStiffness.ComputeSymmetryMetrics(),
                ReducedGeometricSymmetry: globalGeometricStiffness.ComputeSymmetryMetrics(),
                Diagnostics: []);
            return OperationResult<ReducedSystemMatrices>.Succeeded(identityResult);
        }

        int nFree = reductionMap.FreeDofCount;
        int reducedEntries = DenseMatrixBuffer.ValidateAndComputeElementCount(nFree, nFree);
        MatrixStorageOrder kOrder = globalElasticStiffness.StorageOrder;
        MatrixStorageOrder kgOrder = globalGeometricStiffness.StorageOrder;
        var kffValues = new double[reducedEntries];
        var kgffValues = new double[reducedEntries];

        ReadOnlySpan<int> freeToFull = reductionMap.FreeToFullSpan;
        for (int colFree = 0; colFree < nFree; colFree++)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return OperationResult<ReducedSystemMatrices>.Cancelled([
                    Diagnostic.Create(
                        AssemblyDiagnosticCodes.Cancelled,
                        DiagnosticSeverity.Info,
                        AnalysisStage.Reduction,
                        "Matrix reduction was cancelled.")
                ]);
            }

            int colFull = freeToFull[colFree];
            for (int rowFree = 0; rowFree < nFree; rowFree++)
            {
                int rowFull = freeToFull[rowFree];
                int kDst = DenseMatrixBuffer.ComputeFlatIndex(rowFree, colFree, nFree, nFree, kOrder);
                int kgDst = DenseMatrixBuffer.ComputeFlatIndex(rowFree, colFree, nFree, nFree, kgOrder);
                kffValues[kDst] = globalElasticStiffness[rowFull, colFull];
                kgffValues[kgDst] = globalGeometricStiffness[rowFull, colFull];
            }
        }

        DenseMatrixBuffer kff = DenseMatrixBuffer.WrapOwned(nFree, nFree, kffValues, kOrder);
        DenseMatrixBuffer kgff = DenseMatrixBuffer.WrapOwned(nFree, nFree, kgffValues, kgOrder);

        var reduced = new ReducedSystemMatrices(
            ReductionMap: reductionMap,
            ReducedElasticStiffness: kff,
            ReducedGeometricStiffness: kgff,
            ReducedElasticSymmetry: kff.ComputeSymmetryMetrics(),
            ReducedGeometricSymmetry: kgff.ComputeSymmetryMetrics(),
            Diagnostics: []);

        return OperationResult<ReducedSystemMatrices>.Succeeded(reduced);
    }

    private static OperationResult<AssembledSystemMatrices> AssembleCore(
        SectionMesh mesh,
        IReadOnlyDictionary<string, MaterialDefinition> materialsById,
        IReadOnlyList<NodalStressEntry> nodalStresses,
        ReferenceStressResult? referenceStress,
        IReadOnlyList<Diagnostic> upstreamDiagnostics,
        LongitudinalExpansionSpec expansion,
        AssemblyConstraintSpec constraintSpec,
        Action<DebugMatrixSnapshot>? debugSnapshotCallback,
        CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return CreateCancelled(mesh.SectionId);
        }

        var errors = new List<Diagnostic>();

        // 1. Validate v1 end condition
        if (!Enum.IsDefined(expansion.EndCondition))
        {
            errors.Add(Diagnostic.Create(
                AssemblyDiagnosticCodes.UnsupportedEndCondition,
                DiagnosticSeverity.Error,
                AnalysisStage.Assembly,
                $"End condition '{expansion.EndCondition}' is not supported in v1 (supported: S-S, C-C, S-C).",
                entityId: mesh.SectionId));
        }

        // 2. Reject any out-of-scope constraints explicitly (never silently ignore)
        if (constraintSpec.HasUnsupportedConstraints)
        {
            var unsupportedKinds = new List<string>();
            if (constraintSpec.HasExternalSprings) unsupportedKinds.Add("ExternalSprings");
            if (constraintSpec.HasMasterSlaveConstraints) unsupportedKinds.Add("MasterSlaveConstraints");
            if (constraintSpec.HasModalConstraints) unsupportedKinds.Add("ModalConstraints(cFSM/fcFSM)");
            foreach (string customName in constraintSpec.UnrecognizedConstraintNames)
            {
                unsupportedKinds.Add(string.IsNullOrWhiteSpace(customName) ? "UnrecognizedConstraint" : customName);
            }

            errors.Add(Diagnostic.Create(
                AssemblyDiagnosticCodes.UnsupportedConstraintScope,
                DiagnosticSeverity.Error,
                AnalysisStage.Reduction,
                $"Out-of-scope constraints requested for v1 assembly ({string.Join(", ", unsupportedKinds)}). Only internal nodal DOF fixities (SectionNode.DofFlags) and S-S/C-C/S-C longitudinal end conditions are supported in v1.",
                entityId: mesh.SectionId));
        }

        // 3. Validate all strip material references
        var constitutiveByStrip = new StripConstitutiveConstants[mesh.Strips.Count];
        for (int s = 0; s < mesh.Strips.Count; s++)
        {
            SectionStrip strip = mesh.Strips[s];
            if (!materialsById.TryGetValue(strip.MaterialId, out MaterialDefinition? material))
            {
                errors.Add(Diagnostic.Create(
                    AssemblyDiagnosticCodes.MaterialMismatch,
                    DiagnosticSeverity.Error,
                    AnalysisStage.Assembly,
                    $"Strip '{strip.Id}' references unknown material ID '{strip.MaterialId}'.",
                    entityId: strip.Id.ToString(CultureInfo.InvariantCulture)));
            }
            else
            {
                constitutiveByStrip[s] = StripConstitutiveConstants.FromMaterial(material, strip.ThicknessMm);
            }
        }

        // 4. Validate nodal stress coverage and compute strip edge tractions Ty = sigma * t
        IReadOnlyList<StripEndTraction>? stripTractions = null;
        try
        {
            stripTractions = ReferenceStressBuilder.ComputeStripEndTractions(mesh, nodalStresses);
        }
        catch (ArgumentException ex)
        {
            errors.Add(Diagnostic.Create(
                AssemblyDiagnosticCodes.StressCoverageMismatch,
                DiagnosticSeverity.Error,
                AnalysisStage.Assembly,
                ex.Message,
                entityId: mesh.SectionId));
        }

        if (errors.Count > 0 || stripTractions is null)
        {
            return OperationResult<AssembledSystemMatrices>.Failed(Array.AsReadOnly(errors.ToArray()));
        }

        // 5. Build DofMap (preserving arbitrary external node IDs and sparse longitudinal terms)
        int[] externalNodeIds = new int[mesh.Nodes.Count];
        for (int i = 0; i < mesh.Nodes.Count; i++)
        {
            externalNodeIds[i] = mesh.Nodes[i].Id;
        }

        DofMap dofMap;
        try
        {
            dofMap = DofMap.Create(externalNodeIds, expansion.Terms);
        }
        catch (ArgumentOutOfRangeException ex)
        {
            return OperationResult<AssembledSystemMatrices>.Failed([
                Diagnostic.Create(
                    AssemblyDiagnosticCodes.DofCapacityExceeded,
                    DiagnosticSeverity.Error,
                    AnalysisStage.Assembly,
                    ex.Message,
                    entityId: mesh.SectionId)
            ]);
        }

        int nDof = dofMap.TotalDofCount;
        int totalEntries;
        try
        {
            totalEntries = DenseMatrixBuffer.ValidateAndComputeElementCount(nDof, nDof);
        }
        catch (ArgumentOutOfRangeException ex)
        {
            return OperationResult<AssembledSystemMatrices>.Failed([
                Diagnostic.Create(
                    AssemblyDiagnosticCodes.DofCapacityExceeded,
                    DiagnosticSeverity.Error,
                    AnalysisStage.Assembly,
                    ex.Message,
                    entityId: mesh.SectionId)
            ]);
        }

        // 6. Validate nodal fixity reduction map early so all-fixed meshes fail before allocation
        DofReductionMap reductionMap = DofReductionMap.FromMeshNodalFixities(mesh, dofMap);
        if (reductionMap.FreeDofCount == 0)
        {
            return OperationResult<AssembledSystemMatrices>.Failed([
                Diagnostic.Create(
                    AssemblyDiagnosticCodes.NoFreeDofs,
                    DiagnosticSeverity.Error,
                    AnalysisStage.Reduction,
                    $"All {nDof} global DOFs in section '{mesh.SectionId}' are fixed; at least one free DOF is required.",
                    entityId: mesh.SectionId)
            ]);
        }

        // 7. Precompute p x p longitudinal integral table (Task F)
        LongitudinalIntegralTable integralTable = LongitudinalIntegralCalculator.ComputeTable(expansion);

        MatrixStorageOrder storageOrder = constraintSpec.StorageOrder;
        var globalK = new double[totalEntries];
        var globalKg = new double[totalEntries];

        int termCount = expansion.Terms.Count;
        if (constraintSpec.PairSingleTermEnergy &&
            (termCount != 1 || expansion.Terms[0] != 1 || expansion.EndCondition != EndConditionKind.SimplySupported))
            throw new ArgumentException("Paired element energy requires S-S, m=1.", nameof(expansion));

        var stripTermDofs = new int[termCount * StripLocalStiffnessCalculator.LocalDofsPerTerm];
        Span<double> kLocalBlock = stackalloc double[64];
        Span<double> kgLocalBlock = stackalloc double[64];
        Span<double> kGlobalBlock = stackalloc double[64];
        Span<double> kgGlobalBlock = stackalloc double[64];

        string debugCaseId = string.IsNullOrWhiteSpace(constraintSpec.CaseIdForDebugSnapshots)
            ? mesh.SectionId
            : constraintSpec.CaseIdForDebugSnapshots;
        bool emitElemSnapshots = debugSnapshotCallback is not null && constraintSpec.EmitElementDebugSnapshots;

        // 8. Scalar-path strip loop: local K/Kg -> global transform -> scatter-add into K/Kg
        for (int s = 0; s < mesh.Strips.Count; s++)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return CreateCancelled(mesh.SectionId);
            }

            StripElementGeometry geom = StripElementGeometry.FromMesh(mesh, s);
            StripEndTraction traction = stripTractions[s];
            ref readonly StripConstitutiveConstants constitutive = ref constitutiveByStrip[s];

            // Precompute global DOF scatter indices for this strip across all term slots
            // Local/element DOF order per slot: [U1, V1, U2, V2, W1, R1, W2, R2]
            for (int t = 0; t < termCount; t++)
            {
                int o = t * StripLocalStiffnessCalculator.LocalDofsPerTerm;
                stripTermDofs[o + 0] = dofMap.GetIndexBySlot(t, geom.StartNodeIndex, DofKind.U);
                stripTermDofs[o + 1] = dofMap.GetIndexBySlot(t, geom.StartNodeIndex, DofKind.V);
                stripTermDofs[o + 2] = dofMap.GetIndexBySlot(t, geom.EndNodeIndex, DofKind.U);
                stripTermDofs[o + 3] = dofMap.GetIndexBySlot(t, geom.EndNodeIndex, DofKind.V);
                stripTermDofs[o + 4] = dofMap.GetIndexBySlot(t, geom.StartNodeIndex, DofKind.W);
                stripTermDofs[o + 5] = dofMap.GetIndexBySlot(t, geom.StartNodeIndex, DofKind.R);
                stripTermDofs[o + 6] = dofMap.GetIndexBySlot(t, geom.EndNodeIndex, DofKind.W);
                stripTermDofs[o + 7] = dofMap.GetIndexBySlot(t, geom.EndNodeIndex, DofKind.R);
            }

            int elemDim = termCount * StripLocalStiffnessCalculator.LocalDofsPerTerm;
            double[]? elemKL = emitElemSnapshots ? new double[elemDim * elemDim] : null;
            double[]? elemKgL = emitElemSnapshots ? new double[elemDim * elemDim] : null;
            double[]? elemKG = emitElemSnapshots ? new double[elemDim * elemDim] : null;
            double[]? elemKgG = emitElemSnapshots ? new double[elemDim * elemDim] : null;

            bool stripHasStress = traction.StartTractionNPerMm != 0.0 || traction.EndTractionNPerMm != 0.0;

            for (int rowSlot = 0; rowSlot < termCount; rowSlot++)
            {
                int rowDofBase = rowSlot * StripLocalStiffnessCalculator.LocalDofsPerTerm;

                for (int colSlot = 0; colSlot < termCount; colSlot++)
                {
                    // Trial and virtual terms exchange by transpose. Evaluate both orientations
                    // from the same ordered term pair before rotation and scatter.
                    bool reverse = constraintSpec.PairMemberTerms && rowSlot > colSlot;
                    int rowTerm = reverse ? colSlot : rowSlot;
                    int colTerm = reverse ? rowSlot : colSlot;
                    int m = expansion.Terms[rowTerm];
                    LongitudinalIntegralSet integrals = integralTable.GetBySlot(rowTerm, colTerm);
                    if (!integrals.IsCoupled)
                    {
                        continue;
                    }

                    int p = expansion.Terms[colTerm];
                    int colDofBase = colSlot * StripLocalStiffnessCalculator.LocalDofsPerTerm;

                    // Elastic stiffness block: local -> global -> scatter-add
                    StripLocalStiffnessCalculator.ComputeLocalElasticBlock(
                        in constitutive,
                        geom.WidthMm,
                        expansion.LengthMm,
                        m,
                        p,
                        in integrals,
                        kLocalBlock);

                    TransformElementEnergy(
                        kLocalBlock,
                        geom.CosAlpha,
                        geom.SinAlpha,
                        kGlobalBlock, constraintSpec.PairSingleTermEnergy || (constraintSpec.PairMemberTerms && rowSlot == colSlot));
                    if (reverse)
                    {
                        TransposeBlock(kGlobalBlock);
                        TransposeBlock(kLocalBlock);
                    }

                    ScatterAddBlock8x8(
                        globalK,
                        nDof,
                        storageOrder,
                        stripTermDofs,
                        rowDofBase,
                        colDofBase,
                        kGlobalBlock);

                    if (emitElemSnapshots)
                    {
                        StripLocalStiffnessCalculator.WriteBlock8x8(elemKL!, elemDim, rowSlot, colSlot, kLocalBlock, storageOrder);
                        StripLocalStiffnessCalculator.WriteBlock8x8(elemKG!, elemDim, rowSlot, colSlot, kGlobalBlock, storageOrder);
                    }

                    // Geometric stiffness block: local -> global -> scatter-add
                    if (stripHasStress)
                    {
                        StripLocalStiffnessCalculator.ComputeLocalGeometricBlock(
                            geom.WidthMm,
                            expansion.LengthMm,
                            traction.StartTractionNPerMm,
                            traction.EndTractionNPerMm,
                            m,
                            p,
                            in integrals,
                            kgLocalBlock);

                        TransformElementEnergy(
                            kgLocalBlock,
                            geom.CosAlpha,
                            geom.SinAlpha,
                            kgGlobalBlock, constraintSpec.PairSingleTermEnergy || (constraintSpec.PairMemberTerms && rowSlot == colSlot));
                        if (reverse)
                        {
                            TransposeBlock(kgGlobalBlock);
                            TransposeBlock(kgLocalBlock);
                        }

                        ScatterAddBlock8x8(
                            globalKg,
                            nDof,
                            storageOrder,
                            stripTermDofs,
                            rowDofBase,
                            colDofBase,
                            kgGlobalBlock);

                        if (emitElemSnapshots)
                        {
                            StripLocalStiffnessCalculator.WriteBlock8x8(elemKgL!, elemDim, rowSlot, colSlot, kgLocalBlock, storageOrder);
                            StripLocalStiffnessCalculator.WriteBlock8x8(elemKgG!, elemDim, rowSlot, colSlot, kgGlobalBlock, storageOrder);
                        }
                    }
                }
            }

            if (emitElemSnapshots && debugSnapshotCallback is not null)
            {
                string elemPrefix = $"strip_{geom.StripId}";
                const string elemScaleDesc = "Mixed element DOF scale: trans-trans [F/L], trans-rot [F], rot-rot [F*L]; local order [u1,v1,u2,v2,w1,r1,w2,r2] per term slot";
                debugSnapshotCallback(DenseMatrixBuffer.WrapOwned(elemDim, elemDim, elemKL!, storageOrder)
                    .ToDebugSnapshot(debugCaseId, AnalysisStage.ElementFormulation, $"{elemPrefix}_k_local", null, elemScaleDesc));
                debugSnapshotCallback(DenseMatrixBuffer.WrapOwned(elemDim, elemDim, elemKgL!, storageOrder)
                    .ToDebugSnapshot(debugCaseId, AnalysisStage.ElementFormulation, $"{elemPrefix}_kg_local", null, elemScaleDesc));
                debugSnapshotCallback(DenseMatrixBuffer.WrapOwned(elemDim, elemDim, elemKG!, storageOrder)
                    .ToDebugSnapshot(debugCaseId, AnalysisStage.ElementFormulation, $"{elemPrefix}_k_global", null, elemScaleDesc));
                debugSnapshotCallback(DenseMatrixBuffer.WrapOwned(elemDim, elemDim, elemKgG!, storageOrder)
                    .ToDebugSnapshot(debugCaseId, AnalysisStage.ElementFormulation, $"{elemPrefix}_kg_global", null, elemScaleDesc));
            }
        }

        // 9. Wrap global matrices (validating finiteness) and compute symmetry metrics
        DenseMatrixBuffer kMatrix;
        DenseMatrixBuffer kgMatrix;
        try
        {
            kMatrix = DenseMatrixBuffer.WrapOwned(nDof, nDof, globalK, storageOrder);
            kgMatrix = DenseMatrixBuffer.WrapOwned(nDof, nDof, globalKg, storageOrder);
        }
        catch (ArgumentException ex)
        {
            return OperationResult<AssembledSystemMatrices>.Failed([
                Diagnostic.Create(
                    AssemblyDiagnosticCodes.NonFiniteMatrixValue,
                    DiagnosticSeverity.Error,
                    AnalysisStage.Assembly,
                    ex.Message,
                    entityId: mesh.SectionId)
            ]);
        }

        MatrixSymmetryMetrics kSym = kMatrix.ComputeSymmetryMetrics();
        MatrixSymmetryMetrics kgSym = kgMatrix.ComputeSymmetryMetrics();

        if (debugSnapshotCallback is not null)
        {
            const string globalScaleDesc = "Mixed global DOF scale: trans-trans [F/L], trans-rot [F], rot-rot [F*L]; DofMap order per term [U0,V0..Un-1,Vn-1,W0,R0..Wn-1,Rn-1]";
            debugSnapshotCallback(kMatrix.ToDebugSnapshot(debugCaseId, AnalysisStage.Assembly, "K", dofMap, globalScaleDesc));
            debugSnapshotCallback(kgMatrix.ToDebugSnapshot(debugCaseId, AnalysisStage.Assembly, "Kg", dofMap, globalScaleDesc));
        }

        // 10. Reduce to free DOFs (Kff = R^T K R, Kgff = R^T Kg R)
        OperationResult<ReducedSystemMatrices> reduceResult = Reduce(kMatrix, kgMatrix, reductionMap, cancellationToken);
        if (reduceResult.Status == ExecutionStatus.Cancelled)
        {
            return CreateCancelled(mesh.SectionId);
        }

        if (!reduceResult.IsSuccess || reduceResult.Value is null)
        {
            return OperationResult<AssembledSystemMatrices>.Failed(reduceResult.Diagnostics);
        }

        if (debugSnapshotCallback is not null)
        {
            const string reducedScaleDesc = "Reduced free-DOF matrices Kff = R^T K R, Kgff = R^T Kg R (same mixed DOF scale on retained free DOFs)";
            debugSnapshotCallback(reduceResult.Value.ReducedElasticStiffness.ToDebugSnapshot(debugCaseId, AnalysisStage.Reduction, "Kff", dofMap, reducedScaleDesc));
            debugSnapshotCallback(reduceResult.Value.ReducedGeometricStiffness.ToDebugSnapshot(debugCaseId, AnalysisStage.Reduction, "Kgff", dofMap, reducedScaleDesc));
        }

        // 11. Collect diagnostics (including zero Kg warning if stress is identically zero)
        var diagnostics = new List<Diagnostic>(upstreamDiagnostics);
        diagnostics.AddRange(reduceResult.Diagnostics);

        if (kgSym.MaxAbsEntry == 0.0)
        {
            diagnostics.Add(Diagnostic.Create(
                AssemblyDiagnosticCodes.ZeroGeometricStiffness,
                DiagnosticSeverity.Warning,
                AnalysisStage.Assembly,
                $"Assembled geometric stiffness matrix Kg for section '{mesh.SectionId}' is identically zero (zero reference stress or traction).",
                entityId: mesh.SectionId,
                numericValue: 0.0));
        }

        var assembled = new AssembledSystemMatrices(
            SectionId: mesh.SectionId,
            MeshContentHash: mesh.ContentHash,
            Expansion: expansion,
            DofMap: dofMap,
            ReferenceStress: referenceStress,
            StripEndTractions: stripTractions,
            GlobalElasticStiffness: kMatrix,
            GlobalGeometricStiffness: kgMatrix,
            GlobalElasticSymmetry: kSym,
            GlobalGeometricSymmetry: kgSym,
            ReducedSystem: reduceResult.Value,
            MethodVersion: constraintSpec.PairMemberTerms ? PhysicalMemberMethodVersion :
                constraintSpec.OpenBending ? OpenBendingMethodVersion : constraintSpec.PairSingleTermEnergy ? St170MethodVersion : MethodVersion,
            UpstreamReference: UpstreamReference,
            Diagnostics: Array.AsReadOnly(diagnostics.ToArray()));

        return OperationResult<AssembledSystemMatrices>.Succeeded(assembled, assembled.Diagnostics);
    }

    private static void TransposeBlock(Span<double> block)
    {
        for (int j = 1; j < 8; j++)
        for (int i = 0; i < j; i++)
            (block[8*j+i], block[8*i+j]) = (block[8*i+j], block[8*j+i]);
    }

    private static void TransformElementEnergy(ReadOnlySpan<double> local, double c, double s,
        Span<double> global, bool paired)
    {
        if (!paired)
        {
            StripCoordinateTransform.TransformLocalBlockToGlobal(local, c, s, global);
            return;
        }

        // Gamma rotates (u,w) at each node. For a single variational term the
        // coefficient of virtual DOF i and trial DOF j is one bilinear form.
        // Evaluate each unordered pair once, directly from its two local row bases.
        ReadOnlySpan<int> partner = [4, 1, 6, 3, 0, 5, 2, 7];
        ReadOnlySpan<double> primary = [c, 1, c, 1, c, 1, c, 1];
        ReadOnlySpan<double> cross = [-s, 0, -s, 0, s, 0, s, 0];
        for (int j = 0; j < 8; j++)
        for (int i = 0; i <= j; i++)
        {
            if (local[8*j+i] != local[8*i+j])
                throw new InvalidDataException("Single-term local energy violates reciprocity.");
            int pi = partner[i], pj = partner[j];
            double left = primary[i] * local[8*j+i] + cross[i] * local[8*j+pi];
            double right = primary[i] * local[8*pj+i] + cross[i] * local[8*pj+pi];
            double energy = primary[j] * left + cross[j] * right;
            global[8*j+i] = energy;
            global[8*i+j] = energy;
        }
    }

    private static void ScatterAddBlock8x8(
        double[] globalMatrix,
        int nDof,
        MatrixStorageOrder storageOrder,
        int[] stripTermDofs,
        int rowDofBase,
        int colDofBase,
        ReadOnlySpan<double> block8x8ColumnMajor)
    {
        if (storageOrder == MatrixStorageOrder.ColumnMajor)
        {
            for (int c = 0; c < 8; c++)
            {
                int globalColOffset = stripTermDofs[colDofBase + c] * nDof;
                int srcColOffset = c * 8;
                for (int r = 0; r < 8; r++)
                {
                    globalMatrix[globalColOffset + stripTermDofs[rowDofBase + r]] += block8x8ColumnMajor[srcColOffset + r];
                }
            }
        }
        else
        {
            for (int r = 0; r < 8; r++)
            {
                int globalRowOffset = stripTermDofs[rowDofBase + r] * nDof;
                for (int c = 0; c < 8; c++)
                {
                    globalMatrix[globalRowOffset + stripTermDofs[colDofBase + c]] += block8x8ColumnMajor[(c * 8) + r];
                }
            }
        }
    }

    private static OperationResult<AssembledSystemMatrices> CreateCancelled(string sectionId)
        => OperationResult<AssembledSystemMatrices>.Cancelled([
            Diagnostic.Create(
                AssemblyDiagnosticCodes.Cancelled,
                DiagnosticSeverity.Info,
                AnalysisStage.Assembly,
                "Global finite strip matrix assembly was cancelled.",
                entityId: sectionId)
        ]);
}
