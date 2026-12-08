using System.Buffers.Binary;
using System.Security.Cryptography;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Geometry;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.Storage;

/// <summary>Internal control-flow exception carrying a stable storage diagnostic code.</summary>
internal sealed class StoragePackageException : Exception
{
    public StoragePackageException(string code, string message, Exception? inner = null)
        : base(message, inner)
    {
        Code = code;
    }

    public string Code { get; }
}

internal sealed record EigenvectorBlob(string EntryPath, int TotalDofCount, int ModeCount, byte[] Bytes);

/// <summary>Lossless conversion between core/workspace types and package DTOs.</summary>
internal static class ProjectPackageMapper
{
    // ---------- diagnostics ----------

    public static DiagnosticDto ToDto(Diagnostic d) =>
        new(d.Code, d.Severity, d.Stage, d.Reason, d.CaseId, d.EntityId, d.NumericValue, d.Unit);

    public static Diagnostic FromDto(DiagnosticDto d) =>
        Guarded(() => Diagnostic.Create(d.Code, d.Severity, d.Stage, d.Reason, d.CaseId, d.EntityId, d.NumericValue, d.Unit));

    private static IReadOnlyList<DiagnosticDto> ToDto(IReadOnlyList<Diagnostic> items) =>
        items.Select(ToDto).ToArray();

    private static IReadOnlyList<Diagnostic> FromDto(IReadOnlyList<DiagnosticDto> items) =>
        Array.AsReadOnly(items.Select(FromDto).ToArray());

    // ---------- analysis input ----------

    public static InputDto ToDto(AnalysisInput input) => new InputDto(
        input.SchemaVersion,
        ProjectPackageFormat.UnitsLabel,
        input.CaseId,
        input.CaseOrigin,
        input.Source,
        input.InputHash,
        input.AnalysisType,
        ToDto(input.Material),
        ToDto(input.Mesh),
        ToDto(input.Loading),
        input.SignatureSweep?.HalfWavelengthsMm.ToArray(),
        input.MemberAnalysis is { } m ? new MemberSpecDto(m.MemberLengthMm, m.EndCondition, m.LongitudinalTerms.ToArray()) : null,
        new PrecisionDto(
            input.Precision.RequestedModeCount,
            input.Precision.IncludeClusterCompletion,
            input.Precision.NormalizedResidualTolerance,
            input.Precision.SymmetryTolerance,
            input.Precision.PositiveEigenvalueFloor,
            input.Precision.ToleranceVersion))
    {
        FixedAxialForceN = input.FixedAxialForceN
    };

    public static AnalysisInput FromDto(InputDto dto)
    {
        if (!string.Equals(dto.SchemaVersion, ContractMetadata.ContractSchemaVersion, StringComparison.Ordinal))
        {
            throw new StoragePackageException(
                StorageDiagnosticCodes.PackageUnknownVersion,
                $"Analysis input contract schema '{dto.SchemaVersion}' is not supported (expected '{ContractMetadata.ContractSchemaVersion}').");
        }

        if (!string.Equals(dto.Units, ProjectPackageFormat.UnitsLabel, StringComparison.Ordinal))
        {
            throw Schema($"Unit label '{dto.Units}' is not the canonical '{ProjectPackageFormat.UnitsLabel}'.");
        }

        return Guarded(() =>
        {
            MaterialDefinition material = FromDto(dto.Material);
            SectionMesh mesh = FromDto(dto.Mesh);
            LoadingDefinition loading = FromDto(dto.Loading);
            var precision = new SolverPrecisionOptions(
                dto.Precision.RequestedModeCount,
                dto.Precision.IncludeClusterCompletion,
                dto.Precision.NormalizedResidualTolerance,
                dto.Precision.SymmetryTolerance,
                dto.Precision.PositiveEigenvalueFloor,
                dto.Precision.ToleranceVersion);

            switch (dto.AnalysisType)
            {
                case AnalysisType.SignatureCurve:
                    if (dto.HalfWavelengthsMm is null || dto.MemberAnalysis is not null)
                    {
                        throw Schema("Signature-curve input must carry half-wavelengths and no member specification.");
                    }

                    return AnalysisInput.CreateSignatureSweep(
                        dto.CaseId, dto.CaseOrigin, material, mesh, loading,
                        new SignatureSweepSpecification(dto.HalfWavelengthsMm), precision, dto.Source, dto.InputHash, dto.FixedAxialForceN);

                case AnalysisType.GeneralBoundaryMember:
                    if (dto.MemberAnalysis is null || dto.HalfWavelengthsMm is not null || dto.FixedAxialForceN is not null)
                    {
                        throw Schema("Member input must carry a member specification and no half-wavelengths.");
                    }

                    return AnalysisInput.CreateMemberAnalysis(
                        dto.CaseId, dto.CaseOrigin, material, mesh, loading,
                        new MemberAnalysisSpecification(
                            dto.MemberAnalysis.MemberLengthMm,
                            dto.MemberAnalysis.EndCondition,
                            dto.MemberAnalysis.LongitudinalTerms),
                        precision, dto.Source, dto.InputHash);

                default:
                    throw Schema($"Unsupported analysis type '{dto.AnalysisType}'.");
            }
        });
    }

    private static MaterialDto ToDto(MaterialDefinition m) => new(
        m.Id, m.Name, m.Model, m.ExMpa, m.EyMpa, m.NuX, m.NuY, m.ShearModulusMpa,
        m.UnitSystem, m.Source, m.IsShearModulusDerived, m.Notes);

    private static MaterialDefinition FromDto(MaterialDto d)
    {
        MaterialDefinition material = d.IsShearModulusDerived
            ? MaterialDefinition.CreateIsotropic(d.Id, d.Name, d.ExMpa, d.NuX, d.Source, notes: d.Notes)
            : MaterialDefinition.CreateUpstreamPreserved(
                d.Id, d.Name, d.Model, d.ExMpa, d.EyMpa, d.NuX, d.NuY, d.ShearModulusMpa, d.Source, d.UnitSystem, d.Notes);

        bool exact = material.Model == d.Model &&
                     BitEquals(material.ExMpa, d.ExMpa) && BitEquals(material.EyMpa, d.EyMpa) &&
                     BitEquals(material.NuX, d.NuX) && BitEquals(material.NuY, d.NuY) &&
                     BitEquals(material.ShearModulusMpa, d.ShearModulusMpa) &&
                     material.UnitSystem == d.UnitSystem &&
                     material.IsShearModulusDerived == d.IsShearModulusDerived;
        if (!exact)
        {
            throw Schema("Stored material constants are inconsistent with the stored derivation flag.");
        }

        return material;
    }

    private static MeshDto ToDto(SectionMesh mesh) => new(
        mesh.SectionId,
        mesh.SourceKind,
        mesh.TopologyKind,
        mesh.TemplateVersion,
        mesh.ContentHash,
        mesh.Nodes.Select(n => new NodeDto(
            n.Id, n.XMm, n.ZMm, n.DofFlags.FreeU, n.DofFlags.FreeV, n.DofFlags.FreeW, n.DofFlags.FreeR)).ToArray(),
        mesh.Strips.Select(s => new StripDto(
            s.Id, s.StartNodeId, s.EndNodeId, s.ThicknessMm, s.MaterialId, s.RegionId, s.RegionKind)).ToArray());

    private static SectionMesh FromDto(MeshDto d) => Guarded(() =>
    {
        bool plateLayout = d.SourceKind == SectionGeometrySourceKind.CustomPlateLayout;
        if (plateLayout && (d.Strips.Count > CustomPlateMesher.MaximumMeshStrips ||
            d.Nodes.Count > CustomPlateMesher.MaximumMeshStrips + 1 || d.TemplateVersion is not null))
        {
            throw Schema("The custom plate mesh metadata exceeds the limits of layout v1.");
        }

        var mesh = new SectionMesh(
            d.SectionId, d.SourceKind, d.TopologyKind,
            d.Nodes.Select(n => new SectionNode(n.Id, n.XMm, n.ZMm, new NodeDofFlags(n.FreeU, n.FreeV, n.FreeW, n.FreeR))).ToArray(),
            d.Strips.Select(s => new SectionStrip(s.Id, s.StartNodeId, s.EndNodeId, s.ThicknessMm, s.MaterialId, s.RegionId, s.RegionKind)).ToArray(),
            d.TemplateVersion, d.ContentHash);
        if (plateLayout)
        {
            string expected = SectionMeshBuilder.ComputeContentHash(
                mesh.SectionId, mesh.SourceKind, mesh.TopologyKind, mesh.TemplateVersion, mesh.Nodes, mesh.Strips);
            if (!string.Equals(expected, mesh.ContentHash, StringComparison.Ordinal))
            {
                throw new StoragePackageException(StorageDiagnosticCodes.InputHashMismatch, "The custom plate mesh hash does not match its stored content.");
            }

            SectionMeshTopologyReport topology = SectionGeometryValidator.Analyze(mesh);
            if (topology.HasErrors || topology.DetectedTopology != mesh.TopologyKind)
            {
                throw Schema("The stored custom plate mesh has invalid geometry or topology.");
            }
        }

        return mesh;
    });

    private static LoadingDto ToDto(LoadingDefinition l) => new(
        l.Id,
        l.InputKind,
        l.CentroidalLoading?.AxialForceN,
        l.CentroidalLoading?.MomentXMxNmm,
        l.CentroidalLoading?.MomentZMzNmm,
        l.CentroidalLoading?.AxisConvention,
        l.NodalStresses?.Select(e => new NodalStressDto(e.NodeId, e.LongitudinalStressMpa)).ToArray(),
        l.Source,
        l.Description);

    private static LoadingDefinition FromDto(LoadingDto d)
    {
        switch (d.InputKind)
        {
            case LoadingInputKind.CentroidalResultants:
                if (d.AxialForceN is not { } n || d.MomentXMxNmm is not { } mx || d.MomentZMzNmm is not { } mz ||
                    d.AxisConvention is not { } axis || d.NodalStresses is not null)
                {
                    throw Schema("Centroidal loading requires N, Mx, Mz and axis convention, and no nodal stresses.");
                }

                return LoadingDefinition.FromCentroidalResultants(d.Id, new CentroidalLoadingInput(n, mx, mz, axis), d.Source, d.Description);

            case LoadingInputKind.NodalLongitudinalStress:
                if (d.NodalStresses is null || d.AxialForceN is not null || d.MomentXMxNmm is not null || d.MomentZMzNmm is not null)
                {
                    throw Schema("Nodal loading requires nodal stresses and no centroidal resultants.");
                }

                return LoadingDefinition.FromNodalStresses(
                    d.Id, d.NodalStresses.Select(e => new NodalStressEntry(e.NodeId, e.StressMpa)).ToArray(), d.Source, d.Description);

            default:
                throw Schema($"Unsupported loading kind '{d.InputKind}'.");
        }
    }

    // ---------- selection ----------

    public static SelectionKeyDto ToDto(ModeSelectionKey k) => new(
        k.SourceKind, k.DatasetId, k.ModelId, k.ResultDigestSha256, k.LengthKind,
        k.OriginalLengthIndex, k.OriginalModeNumber, k.ClusterOrBasisId);

    public static ModeSelectionKey FromDto(SelectionKeyDto d, long projectVersion) => Guarded(() => new ModeSelectionKey(
        d.SourceKind, d.DatasetId, d.ModelId, d.ResultDigestSha256, d.LengthKind,
        d.OriginalLengthIndex, d.OriginalModeNumber, d.ClusterOrBasisId, projectVersion));

    // ---------- result descriptor ----------

    public static ResultDto ToDto(
        WorkspaceResultDescriptor descriptor,
        ResultStalenessState effectiveStaleness,
        List<EigenvectorBlob> blobs)
    {
        ResultProvenanceDescriptor p = descriptor.Provenance;
        return new ResultDto(
            descriptor.ResultId,
            new ProvenanceDto(
                p.SourceKind, p.DatasetId, p.ModelId, p.ResultDigestSha256, p.UnitsSummary, p.IsReadOnlyReference,
                p.IsSyntheticDevelopmentOnly,
                // A package can never carry trust; the flag is re-derived by the host from its own verified manifests.
                IsVerifiedTrustedManifest: false,
                p.UnderlyingFrozenSourceKind, p.ImportChannel, p.SourcePathOrManifestId, p.UpstreamCommit),
            effectiveStaleness,
            descriptor.SummaryClassificationStatus,
            descriptor.ClassificationNotice,
            descriptor.IsEligibleForDesignCodeInput,
            descriptor.BoundInputHash,
            descriptor.BoundMeshHash,
            descriptor.ResultSectionMesh is { } mesh ? ToDto(mesh) : null,
            descriptor.AnalysisResult is { } result ? ToDto(result, descriptor.ResultSectionMesh, blobs) : null,
            descriptor.LengthCount,
            descriptor.ModeCountPerLength);
    }

    private static AnalysisResultDto ToDto(AnalysisResult r, SectionMesh? resultMesh, List<EigenvectorBlob> blobs)
    {
        if (!string.IsNullOrWhiteSpace(r.Manifest.DesignCodeStandardVersion) ||
            !string.Equals(r.Manifest.DesignCodeStandardApplicability, ContractMetadata.DesignCodeStandardNotApplicable, StringComparison.Ordinal))
        {
            throw new StoragePackageException(
                StorageDiagnosticCodes.ForgedApprovalRejected,
                "Analysis run manifest cannot carry design-code approval or applicability in Alpha 2.");
        }

        IReadOnlyList<int>? meshNodeIds = resultMesh?.Nodes.Select(n => n.Id).ToArray();
        var points = new List<PointDto>(r.Points.Count);
        for (int i = 0; i < r.Points.Count; i++)
        {
            points.Add(ToDto(r.Points[i], i, meshNodeIds, blobs));
        }

        RunManifest m = r.Manifest;
        return new AnalysisResultDto(
            r.CaseId, r.CaseOrigin, r.AnalysisType, r.ExecutionStatus, r.ConvergenceStatus,
            r.AlgorithmBenchmarkStatus, r.EngineeringAcceptanceStatus,
            new RunManifestDto(
                m.SchemaVersion, m.InputHash, m.MeshHash, m.CoreVersion, m.CoreCommit, m.PinnedUpstreamCommit,
                m.MethodVersion, m.ToleranceVersion, m.RuntimePlatform, m.ProcessArchitecture, m.SolverBackendName,
                m.SolverBackendVersion, m.ThreadCount, m.EvidenceId, m.ApplicableScope,
                m.DesignCodeStandardVersion, m.DesignCodeStandardApplicability),
            ToDto(r.ReferenceStress),
            points,
            ToDto(r.Diagnostics))
        {
            FixedStress = ToDto(r.FixedStress),
            SignatureScan = r.SignatureScan
        };
    }

    private static ReferenceStressDto? ToDto(ReferenceStressResult? stress) => stress is { } rs
        ? new ReferenceStressDto(
            rs.LoadingId, rs.MeshContentHash,
            rs.NodalStresses.Select(e => new NodalStressDto(e.NodeId, e.LongitudinalStressMpa)).ToArray(),
            rs.ReferenceAxialForceN, rs.ReferenceMomentXMxNmm, rs.ReferenceMomentZMzNmm,
            rs.BackCalculatedAxialForceN, rs.BackCalculatedMomentXMxNmm, rs.BackCalculatedMomentZMzNmm,
            rs.AxialForceIntegrationResidualN, rs.MomentXIntegrationResidualNmm, rs.MomentZIntegrationResidualNmm,
            ToDto(rs.Diagnostics))
        : null;

    private static PointDto ToDto(LengthAnalysisPointResult p, int index, IReadOnlyList<int>? meshNodeIds, List<EigenvectorBlob> blobs)
    {
        ValidatePointHeader(p.LengthKind, p.LengthMm, p.EndCondition, p.LongitudinalTerms,
            p.RequestedModeCount, p.ValidPositiveRootCount, p.MissingRootCount, StorageDiagnosticCodes.InvalidSaveRequest);

        DofMapDto? dofMap = null;
        string? entry = null;
        if (p.Modes.Count > 0)
        {
            DofMap first = p.Modes[0].DofMap;
            if (!first.LongitudinalTerms.SequenceEqual(p.LongitudinalTerms))
            {
                throw new StoragePackageException(
                    StorageDiagnosticCodes.InvalidSaveRequest,
                    $"Modes at length point {index} have DOF map longitudinal terms that do not match the point's longitudinal terms.");
            }

            if (meshNodeIds is not null && !first.ExternalNodeIds.SequenceEqual(meshNodeIds))
            {
                throw new StoragePackageException(
                    StorageDiagnosticCodes.InvalidSaveRequest,
                    $"Modes at length point {index} have DOF map node IDs that do not match the result section mesh.");
            }

            var seenModeIndices = new HashSet<int>();
            foreach (BucklingMode mode in p.Modes)
            {
                if (!seenModeIndices.Add(mode.ModeIndex))
                {
                    throw new StoragePackageException(
                        StorageDiagnosticCodes.InvalidSaveRequest,
                        $"Duplicate mode index {mode.ModeIndex} at length point {index}.");
                }

                if (!first.ExternalNodeIds.SequenceEqual(mode.DofMap.ExternalNodeIds) ||
                    !first.LongitudinalTerms.SequenceEqual(mode.DofMap.LongitudinalTerms))
                {
                    throw new StoragePackageException(
                        StorageDiagnosticCodes.InvalidSaveRequest,
                        $"Modes at length point {index} do not share one DOF map; cannot store them in one eigenvector block.");
                }
            }

            dofMap = new DofMapDto(first.ExternalNodeIds.ToArray(), first.LongitudinalTerms.ToArray());
            entry = ProjectPackageFormat.EigenvectorEntryPath(index);

            int total = first.TotalDofCount;
            var bytes = new byte[checked(8 * total * p.Modes.Count)];
            for (int k = 0; k < p.Modes.Count; k++)
            {
                ReadOnlySpan<double> vector = p.Modes[k].RawEigenvector.Span;
                for (int j = 0; j < total; j++)
                {
                    BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(8 * ((k * total) + j), 8), vector[j]);
                }
            }

            blobs.Add(new EigenvectorBlob(entry, total, p.Modes.Count, bytes));
        }

        return new PointDto(
            p.LengthKind, p.LengthMm, p.EndCondition, p.LongitudinalTerms.ToArray(),
            p.RequestedModeCount, p.ValidPositiveRootCount, p.MissingRootCount,
            ToDto(p.Diagnostics), dofMap, entry,
            p.Modes.Select(m => new ModeDto(
                m.ModeIndex, m.LoadFactorLambda, m.CriticalAxialForceN, m.CriticalMomentXMxNmm, m.CriticalMomentZMzNmm,
                m.NormalizationRule, m.PreNormalizationScale, m.NormalizedResidual, m.ClusterId,
                ToDto(m.Classification))).ToArray())
        {
            BucklingStatus = p.BucklingStatus
        };
    }

    private static ClassificationDto ToDto(ModeClassificationResult c) => new(
        c.Status, c.Method, c.MethodVersion, c.GlobalContribution, c.DistortionalContribution, c.LocalContribution,
        c.OtherOrEnergyDeviationContribution, c.ResidualMeaningNote, c.BasisDescription, c.UnclassifiedReason,
        c.IsEligibleForDesignCodeInput);

    /// <summary>
    /// Rebuilds a descriptor. Self-claimed trust is never honoured: Passed statuses are reset to NotRun and the
    /// trusted-manifest flag is cleared (both reported); design-code eligibility is rejected outright.
    /// </summary>
    public static WorkspaceResultDescriptor FromDto(
        ResultDto d,
        IReadOnlyDictionary<string, byte[]> entries,
        IReadOnlyDictionary<string, EigenvectorBinaryDescriptor> descriptors,
        List<Diagnostic> diagnostics)
    {
        if (d.IsEligibleForDesignCodeInput)
        {
            throw new StoragePackageException(
                StorageDiagnosticCodes.ForgedApprovalRejected,
                "The package claims design-code eligibility for its result, which Alpha 2 never grants.");
        }

        ProvenanceDto p = d.Provenance;
        bool trusted = p.IsVerifiedTrustedManifest;
        if (trusted)
        {
            diagnostics.Add(Diagnostic.Create(
                StorageDiagnosticCodes.TrustFlagStripped, DiagnosticSeverity.Warning, AnalysisStage.Storage,
                "The package claimed a verified trusted manifest for its result; the claim was cleared.",
                entityId: d.ResultId));
        }

        if (p.SourceKind == ResultSourceKind.Synthetic)
        {
            diagnostics.Add(Diagnostic.Create(
                StorageDiagnosticCodes.SyntheticResultLoaded, DiagnosticSeverity.Warning, AnalysisStage.Storage,
                "The package holds a synthetic development-only result; it must not be shown as an engineering result.",
                entityId: d.ResultId));
        }

        return Guarded(() =>
        {
            var provenance = new ResultProvenanceDescriptor(
                p.SourceKind, p.DatasetId, p.ModelId, p.ResultDigestSha256, p.UnitsSummary, p.IsReadOnlyReference,
                p.IsSyntheticDevelopmentOnly, isVerifiedTrustedManifest: false,
                p.UnderlyingFrozenSourceKind, p.ImportChannel, p.SourcePathOrManifestId, p.UpstreamCommit);

            SectionMesh? resultMesh = d.ResultSectionMesh is { } mesh ? FromDto(mesh) : null;
            AnalysisResult? analysis = d.AnalysisResult is { } a ? FromDto(a, resultMesh, entries, descriptors, diagnostics) : null;
            if (analysis is null && descriptors.Count > 0)
            {
                throw new StoragePackageException(
                    StorageDiagnosticCodes.EigenvectorMismatch,
                    "Eigenvector descriptors exist without an analysis result.");
            }

            return new WorkspaceResultDescriptor(
                d.ResultId, provenance, boundProjectVersion: 0, d.StalenessState, d.SummaryClassificationStatus,
                d.ClassificationNotice, isEligibleForDesignCodeInput: false, d.BoundInputHash, d.BoundMeshHash,
                resultMesh, analysis, d.LengthCount, d.ModeCountPerLength);
        });
    }

    private static AnalysisResult FromDto(
        AnalysisResultDto d,
        SectionMesh? resultMesh,
        IReadOnlyDictionary<string, byte[]> entries,
        IReadOnlyDictionary<string, EigenvectorBinaryDescriptor> descriptors,
        List<Diagnostic> diagnostics)
    {
        if (string.IsNullOrWhiteSpace(d.CaseId))
        {
            throw Schema("Analysis result case ID must be non-empty.");
        }

        RunManifestDto m = d.Manifest;
        if (!string.Equals(m.SchemaVersion, ContractMetadata.ContractSchemaVersion, StringComparison.Ordinal))
        {
            throw new StoragePackageException(
                StorageDiagnosticCodes.PackageUnknownVersion,
                $"Run manifest contract schema '{m.SchemaVersion}' is not supported (expected '{ContractMetadata.ContractSchemaVersion}').");
        }

        if (!string.IsNullOrWhiteSpace(m.DesignCodeStandardVersion) ||
            !string.Equals(m.DesignCodeStandardApplicability, ContractMetadata.DesignCodeStandardNotApplicable, StringComparison.Ordinal))
        {
            throw new StoragePackageException(
                StorageDiagnosticCodes.ForgedApprovalRejected,
                "The package run manifest claims design-code applicability or standard version, which Alpha 2 never grants.");
        }

        if (m.ThreadCount < 0 ||
            string.IsNullOrWhiteSpace(m.InputHash) ||
            string.IsNullOrWhiteSpace(m.MeshHash) ||
            string.IsNullOrWhiteSpace(m.CoreVersion) ||
            string.IsNullOrWhiteSpace(m.CoreCommit) ||
            string.IsNullOrWhiteSpace(m.PinnedUpstreamCommit) ||
            string.IsNullOrWhiteSpace(m.MethodVersion) ||
            string.IsNullOrWhiteSpace(m.ToleranceVersion) ||
            string.IsNullOrWhiteSpace(m.RuntimePlatform) ||
            string.IsNullOrWhiteSpace(m.ProcessArchitecture) ||
            string.IsNullOrWhiteSpace(m.SolverBackendName) ||
            string.IsNullOrWhiteSpace(m.SolverBackendVersion) ||
            string.IsNullOrWhiteSpace(m.ApplicableScope))
        {
            throw Schema("Run manifest is missing required metadata or has an invalid thread count.");
        }

        VerificationStatus benchmark = Distrust(d.AlgorithmBenchmarkStatus, "AlgorithmBenchmarkStatus", d.CaseId, diagnostics);
        VerificationStatus acceptance = Distrust(d.EngineeringAcceptanceStatus, "EngineeringAcceptanceStatus", d.CaseId, diagnostics);

        IReadOnlyList<int>? meshNodeIds = resultMesh?.Nodes.Select(n => n.Id).ToArray();
        var usedEigenvectors = new HashSet<string>(StringComparer.Ordinal);
        var points = new List<LengthAnalysisPointResult>(d.Points.Count);
        foreach (PointDto point in d.Points)
        {
            points.Add(FromDto(point, meshNodeIds, entries, descriptors, usedEigenvectors));
        }

        foreach (string path in descriptors.Keys)
        {
            if (!usedEigenvectors.Contains(path))
            {
                throw new StoragePackageException(
                    StorageDiagnosticCodes.EigenvectorMismatch,
                    $"Eigenvector descriptor '{path}' is not referenced by any length point.");
            }
        }

        return new AnalysisResult(
            d.CaseId, d.CaseOrigin, d.AnalysisType, d.ExecutionStatus, d.ConvergenceStatus, benchmark, acceptance,
            new RunManifest(
                m.SchemaVersion, m.InputHash, m.MeshHash, m.CoreVersion, m.CoreCommit, m.PinnedUpstreamCommit,
                m.MethodVersion, m.ToleranceVersion, m.RuntimePlatform, m.ProcessArchitecture, m.SolverBackendName,
                m.SolverBackendVersion, m.ThreadCount, m.EvidenceId, m.ApplicableScope,
                m.DesignCodeStandardVersion, m.DesignCodeStandardApplicability),
            d.ReferenceStress is { } rs ? FromDto(rs) : null,
            Array.AsReadOnly(points.ToArray()),
            FromDto(d.Diagnostics))
        {
            FixedStress = d.FixedStress is { } fixedStress ? FromDto(fixedStress) : null,
            SignatureScan = d.SignatureScan
        };
    }

    private static ReferenceStressResult FromDto(ReferenceStressDto rs)
    {
        if (string.IsNullOrWhiteSpace(rs.LoadingId))
        {
            throw Schema("Reference stress loading ID must be non-empty.");
        }

        var seenNodes = new HashSet<int>();
        var stresses = new NodalStressEntry[rs.NodalStresses.Count];
        for (int i = 0; i < rs.NodalStresses.Count; i++)
        {
            NodalStressDto entry = rs.NodalStresses[i];
            if (!seenNodes.Add(entry.NodeId))
            {
                throw Schema($"Duplicate nodal stress entry for node ID {entry.NodeId} in reference stress.");
            }

            stresses[i] = new NodalStressEntry(entry.NodeId, entry.StressMpa);
        }

        return new ReferenceStressResult(
            rs.LoadingId, rs.MeshContentHash,
            Array.AsReadOnly(stresses),
            UnitConverter.RequireFinite(rs.ReferenceAxialForceN, nameof(rs.ReferenceAxialForceN)),
            UnitConverter.RequireFinite(rs.ReferenceMomentXMxNmm, nameof(rs.ReferenceMomentXMxNmm)),
            UnitConverter.RequireFinite(rs.ReferenceMomentZMzNmm, nameof(rs.ReferenceMomentZMzNmm)),
            UnitConverter.RequireFinite(rs.BackCalculatedAxialForceN, nameof(rs.BackCalculatedAxialForceN)),
            UnitConverter.RequireFinite(rs.BackCalculatedMomentXMxNmm, nameof(rs.BackCalculatedMomentXMxNmm)),
            UnitConverter.RequireFinite(rs.BackCalculatedMomentZMzNmm, nameof(rs.BackCalculatedMomentZMzNmm)),
            UnitConverter.RequireFinite(rs.AxialForceIntegrationResidualN, nameof(rs.AxialForceIntegrationResidualN)),
            UnitConverter.RequireFinite(rs.MomentXIntegrationResidualNmm, nameof(rs.MomentXIntegrationResidualNmm)),
            UnitConverter.RequireFinite(rs.MomentZIntegrationResidualNmm, nameof(rs.MomentZIntegrationResidualNmm)),
            FromDto(rs.Diagnostics));
    }

    public static VerificationStatus Distrust(
        VerificationStatus claimed,
        string field,
        string entityId,
        List<Diagnostic> diagnostics)
    {
        if (claimed != VerificationStatus.Passed)
        {
            return claimed;
        }

        diagnostics.Add(Diagnostic.Create(
            StorageDiagnosticCodes.ApprovalNotTrusted, DiagnosticSeverity.Warning, AnalysisStage.Storage,
            $"The package claims {field} = Passed. A file cannot approve itself; the status was reset to NotRun.",
            entityId: entityId));
        return VerificationStatus.NotRun;
    }

    private static LengthAnalysisPointResult FromDto(
        PointDto p,
        IReadOnlyList<int>? meshNodeIds,
        IReadOnlyDictionary<string, byte[]> entries,
        IReadOnlyDictionary<string, EigenvectorBinaryDescriptor> descriptors,
        HashSet<string> usedEigenvectors)
    {
        ValidatePointHeader(p.LengthKind, p.LengthMm, p.EndCondition, p.LongitudinalTerms,
            p.RequestedModeCount, p.ValidPositiveRootCount, p.MissingRootCount, StorageDiagnosticCodes.PackageSchemaInvalid);

        var modes = new List<BucklingMode>(p.Modes.Count);
        if (p.Modes.Count > 0)
        {
            if (p.DofMap is null || p.EigenvectorEntry is null)
            {
                throw Schema("A length point with modes must carry a DOF map and an eigenvector entry.");
            }

            if (!usedEigenvectors.Add(p.EigenvectorEntry))
            {
                throw new StoragePackageException(
                    StorageDiagnosticCodes.EigenvectorMismatch,
                    $"Eigenvector entry '{p.EigenvectorEntry}' is referenced by more than one length point.");
            }

            DofMap dofMap = Guarded(() => DofMap.Create(p.DofMap.ExternalNodeIds, p.DofMap.LongitudinalTerms));
            if (!dofMap.LongitudinalTerms.SequenceEqual(p.LongitudinalTerms))
            {
                throw new StoragePackageException(
                    StorageDiagnosticCodes.EigenvectorMismatch,
                    $"Eigenvector DOF map longitudinal terms do not match the length point's longitudinal terms.");
            }

            if (meshNodeIds is not null && !dofMap.ExternalNodeIds.SequenceEqual(meshNodeIds))
            {
                throw new StoragePackageException(
                    StorageDiagnosticCodes.EigenvectorMismatch,
                    $"Eigenvector DOF map node IDs do not match the result section mesh.");
            }

            if (!descriptors.TryGetValue(p.EigenvectorEntry, out EigenvectorBinaryDescriptor? descriptor) ||
                !entries.TryGetValue(p.EigenvectorEntry, out byte[]? bytes))
            {
                throw new StoragePackageException(
                    StorageDiagnosticCodes.EntryMissing,
                    $"Eigenvector entry '{p.EigenvectorEntry}' or its descriptor is missing.");
            }

            long expected = 8L * dofMap.TotalDofCount * p.Modes.Count;
            if (descriptor.TotalDofCount != dofMap.TotalDofCount || descriptor.ModeCount != p.Modes.Count ||
                !descriptor.IsLittleEndian || descriptor.ElementType != ProjectPackageFormat.EigenvectorElementType ||
                bytes.LongLength != expected)
            {
                throw new StoragePackageException(
                    StorageDiagnosticCodes.EigenvectorMismatch,
                    $"Eigenvector entry '{p.EigenvectorEntry}' does not match its descriptor, DOF map or mode count.");
            }

            string actualHash = Convert.ToHexStringLower(SHA256.HashData(bytes));
            if (!string.Equals(actualHash, descriptor.ContentSha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new StoragePackageException(
                    StorageDiagnosticCodes.EntryHashMismatch,
                    $"Eigenvector entry '{p.EigenvectorEntry}' content hash differs from its descriptor.");
            }

            int total = dofMap.TotalDofCount;
            var vector = new double[total];
            var seenModeIndices = new HashSet<int>();
            for (int k = 0; k < p.Modes.Count; k++)
            {
                ModeDto m = p.Modes[k];
                if (!seenModeIndices.Add(m.ModeIndex))
                {
                    throw Schema($"Duplicate mode index {m.ModeIndex} at length {p.LengthMm} mm.");
                }

                for (int j = 0; j < total; j++)
                {
                    vector[j] = BinaryPrimitives.ReadDoubleLittleEndian(bytes.AsSpan(8 * ((k * total) + j), 8));
                }

                modes.Add(Guarded(() => new BucklingMode(
                    m.ModeIndex, m.LoadFactorLambda, m.CriticalAxialForceN, m.CriticalMomentXMxNmm, m.CriticalMomentZMzNmm,
                    vector, dofMap, m.NormalizationRule, m.PreNormalizationScale, m.NormalizedResidual, m.ClusterId,
                    FromDto(m.Classification))));
            }
        }
        else if (p.DofMap is not null || p.EigenvectorEntry is not null)
        {
            throw Schema("A length point with no modes must not carry a DOF map or eigenvector entry.");
        }

        return new LengthAnalysisPointResult(
            p.LengthKind, p.LengthMm, p.EndCondition, Array.AsReadOnly(p.LongitudinalTerms.ToArray()),
            Array.AsReadOnly(modes.ToArray()), p.RequestedModeCount, p.ValidPositiveRootCount, p.MissingRootCount,
            FromDto(p.Diagnostics))
        {
            BucklingStatus = p.BucklingStatus
        };
    }

    private static void ValidatePointHeader(
        LengthParameterKind lengthKind,
        double lengthMm,
        EndConditionKind endCondition,
        IReadOnlyList<int> longitudinalTerms,
        int requestedModeCount,
        int validPositiveRootCount,
        int missingRootCount,
        string errorCode)
    {
        if (!Enum.IsDefined(lengthKind) || !Enum.IsDefined(endCondition))
        {
            throw new StoragePackageException(errorCode, "Length point specifies an unknown length kind or end condition.");
        }

        if (!double.IsFinite(lengthMm) || lengthMm <= 0.0)
        {
            throw new StoragePackageException(errorCode, $"Length point length ({lengthMm}) must be finite and positive.");
        }

        if (longitudinalTerms is null || longitudinalTerms.Count == 0)
        {
            throw new StoragePackageException(errorCode, "Length point requires at least one longitudinal term.");
        }

        int prev = 0;
        for (int i = 0; i < longitudinalTerms.Count; i++)
        {
            int term = longitudinalTerms[i];
            if (term <= 0 || (i > 0 && term <= prev))
            {
                throw new StoragePackageException(errorCode, "Length point longitudinal terms must be strictly ascending positive integers.");
            }

            prev = term;
        }

        if (requestedModeCount < 0 || validPositiveRootCount < 0 || missingRootCount < 0)
        {
            throw new StoragePackageException(errorCode, "Length point root counts must be non-negative.");
        }
    }

    private static ModeClassificationResult FromDto(ClassificationDto c)
    {
        if (c.IsEligibleForDesignCodeInput)
        {
            throw new StoragePackageException(
                StorageDiagnosticCodes.ForgedApprovalRejected,
                "The package claims a mode is eligible for design-code input, which Alpha 2 never grants.");
        }

        return c.Status switch
        {
            ModeClassificationStatus.Unclassified => ModeClassificationResult.CreateUnclassified(
                c.UnclassifiedReason ?? throw Schema("Unclassified mode lacks a reason."), c.Method, c.MethodVersion),
            ModeClassificationStatus.Classified or ModeClassificationStatus.Mixed => ModeClassificationResult.CreateClassified(
                c.Status, c.Method, c.MethodVersion ?? throw Schema("Classified mode lacks a method version."),
                c.GlobalContribution ?? throw Schema("Classified mode lacks a global share."),
                c.DistortionalContribution ?? throw Schema("Classified mode lacks a distortional share."),
                c.LocalContribution ?? throw Schema("Classified mode lacks a local share."),
                c.OtherOrEnergyDeviationContribution ?? throw Schema("Classified mode lacks the other/deviation share."),
                c.ResidualMeaningNote ?? throw Schema("Classified mode lacks a residual meaning note."),
                c.BasisDescription ?? throw Schema("Classified mode lacks a basis description.")),
            _ => throw Schema($"Mode classification status '{c.Status}' cannot appear on a stored mode.")
        };
    }

    // ---------- helpers ----------

    public static bool BitEquals(double a, double b) =>
        BitConverter.DoubleToInt64Bits(a) == BitConverter.DoubleToInt64Bits(b);

    private static StoragePackageException Schema(string message) =>
        new(StorageDiagnosticCodes.PackageSchemaInvalid, message);

    private static T Guarded<T>(Func<T> build)
    {
        try
        {
            return build();
        }
        catch (StoragePackageException)
        {
            throw;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or InvalidOperationException
                                       or OverflowException or KeyNotFoundException)
        {
            throw new StoragePackageException(StorageDiagnosticCodes.PackageSchemaInvalid, ex.Message, ex);
        }
    }
}
