using Animusphere.Cufsm.Engineering;

namespace Animusphere.Cufsm.Contracts;

/// <summary>
/// Midline thin-walled section properties computed from a discretized SectionMesh.
/// Properties that are undefined or unimplemented for a given topology (e.g., closed-section Cw / shear center,
/// or non-unique principal axis angle on square tubes) MUST be marked Unavailable with a clear reason.
/// </summary>
public sealed record SectionPropertiesResult(
    string SectionId,
    string? MeshContentHash,
    string MethodName,
    string MethodVersion,
    double AreaMm2,
    double CentroidXMm,
    double CentroidZMm,
    double IxxMm4,
    double IzzMm4,
    double IxzMm4,
    double PrincipalI1Mm4,
    double PrincipalI2Mm4,
    ComputedProperty<double> PrincipalAxisAngleRad,
    ComputedProperty<double> TorsionConstantJMm4,
    ComputedProperty<double> WarpingConstantCwMm6,
    ComputedProperty<double> ShearCenterXMm,
    ComputedProperty<double> ShearCenterZMm,
    IReadOnlyList<Diagnostic> Diagnostics)
{
    /// <summary>
    /// Reads the strong-axis angle from +x toward +z. Never substitute zero for
    /// an unavailable direction. This accessor does not certify bending stiffness.
    /// </summary>
    public bool TryGetPrincipalAxisAngle(out AngleRad angle)
    {
        angle = default;
        if (PrincipalAxisAngleRad is not { IsAvailable: true, Unit: CanonicalUnits.Angle, Value: double theta } ||
            !double.IsFinite(theta) || theta <= -Math.PI / 2 || theta > Math.PI / 2 ||
            !double.IsFinite(PrincipalI1Mm4) || !double.IsFinite(PrincipalI2Mm4) ||
            PrincipalI2Mm4 < 0 || PrincipalI1Mm4 <= PrincipalI2Mm4)
        {
            return false;
        }

        // Reject a spurious available angle even on externally constructed records.
        double mean = 0.5 * PrincipalI1Mm4 + 0.5 * PrincipalI2Mm4;
        if (PrincipalI1Mm4 - PrincipalI2Mm4 <= EqualInertiaTolerance * mean)
            return false;

        angle = new AngleRad(theta);
        return true;
    }

    // Kept in sync by B tests without depending on the section implementation.
    internal const double EqualInertiaTolerance = 1e-10;
}

public enum LoadingInputKind
{
    /// <summary>Centroidal axial force N and bending moments Mx, Mz (mutually exclusive with NodalLongitudinalStress).</summary>
    CentroidalResultants = 0,

    /// <summary>Explicit per-node longitudinal stress values (mutually exclusive with CentroidalResultants).</summary>
    NodalLongitudinalStress = 1
}

/// <summary>
/// Reference resultant loads in canonical units (N, N*mm).
/// Positive N is compression; positive Mx compresses +z (for Ixz = 0); positive Mz tensions +x (for Ixz = 0).
/// </summary>
public sealed record CentroidalLoadingInput
{
    public CentroidalLoadingInput(
        double axialForceN,
        double momentXMxNmm,
        double momentZMzNmm,
        MomentAxisConvention axisConvention = MomentAxisConvention.CentroidalGeometricAxes)
    {
        AxialForceN = UnitConverter.RequireFinite(axialForceN, nameof(axialForceN));
        MomentXMxNmm = UnitConverter.RequireFinite(momentXMxNmm, nameof(momentXMxNmm));
        MomentZMzNmm = UnitConverter.RequireFinite(momentZMzNmm, nameof(momentZMzNmm));
        AxisConvention = axisConvention;
    }

    public static CentroidalLoadingInput FromGeometricAxes(double axialForceN, double momentMxNmm, double momentMzNmm)
        => new(axialForceN, momentMxNmm, momentMzNmm, MomentAxisConvention.CentroidalGeometricAxes);

    /// <summary>
    /// Describes a principal-axis request without authorizing it. Schema 1.0.0 stores
    /// M11 and M22 in the two legacy moment slots tagged PrincipalAxes.
    /// </summary>
    public static CentroidalLoadingInput FromPrincipalAxes(double axialForceN, double momentM11Nmm, double momentM22Nmm)
        => new(axialForceN, momentM11Nmm, momentM22Nmm, MomentAxisConvention.PrincipalAxes);

    public double AxialForceN { get; }
    public double MomentXMxNmm { get; }
    public double MomentZMzNmm { get; }
    public MomentAxisConvention AxisConvention { get; }
}

public sealed record NodalStressEntry
{
    public NodalStressEntry(int nodeId, double longitudinalStressMpa)
    {
        NodeId = nodeId;
        LongitudinalStressMpa = UnitConverter.RequireFinite(longitudinalStressMpa, nameof(longitudinalStressMpa));
    }

    public int NodeId { get; }

    /// <summary>Longitudinal stress in MPa (or preserved upstream stress unit). Compression is positive.</summary>
    public double LongitudinalStressMpa { get; }
}

/// <summary>
/// Strictly enforces mutual exclusion between CentroidalResultants and NodalLongitudinalStress
/// so the same load cannot be double-counted.
/// </summary>
public sealed record LoadingDefinition
{
    private LoadingDefinition(
        string id,
        LoadingInputKind inputKind,
        CentroidalLoadingInput? centroidalLoading,
        IReadOnlyList<NodalStressEntry>? nodalStresses,
        string source,
        string? description)
    {
        Id = id;
        InputKind = inputKind;
        CentroidalLoading = centroidalLoading;
        NodalStresses = nodalStresses;
        Source = source;
        Description = description;
    }

    public string Id { get; }
    public LoadingInputKind InputKind { get; }
    public CentroidalLoadingInput? CentroidalLoading { get; }
    public IReadOnlyList<NodalStressEntry>? NodalStresses { get; }
    public string Source { get; }
    public string? Description { get; }

    public static LoadingDefinition FromCentroidalResultants(
        string id,
        CentroidalLoadingInput centroidalLoading,
        string source,
        string? description = null)
    {
        RequireNonEmpty(id, nameof(id));
        RequireNonEmpty(source, nameof(source));
        ArgumentNullException.ThrowIfNull(centroidalLoading);

        return new LoadingDefinition(
            id,
            LoadingInputKind.CentroidalResultants,
            centroidalLoading,
            nodalStresses: null,
            source,
            description);
    }

    public static LoadingDefinition FromNodalStresses(
        string id,
        IReadOnlyList<NodalStressEntry> nodalStresses,
        string source,
        string? description = null)
    {
        RequireNonEmpty(id, nameof(id));
        RequireNonEmpty(source, nameof(source));
        ArgumentNullException.ThrowIfNull(nodalStresses);

        if (nodalStresses.Count == 0)
        {
            throw new ArgumentException("At least one nodal stress entry is required.", nameof(nodalStresses));
        }

        var seenNodes = new HashSet<int>();
        foreach (NodalStressEntry entry in nodalStresses)
        {
            if (!seenNodes.Add(entry.NodeId))
            {
                throw new ArgumentException($"Duplicate nodal stress entry for node ID '{entry.NodeId}'.", nameof(nodalStresses));
            }
        }

        return new LoadingDefinition(
            id,
            LoadingInputKind.NodalLongitudinalStress,
            centroidalLoading: null,
            Array.AsReadOnly(nodalStresses.ToArray()),
            source,
            description);
    }

    private static void RequireNonEmpty(string value, string paramName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("Value cannot be null or whitespace.", paramName);
        }
    }
}

/// <summary>
/// All moment fields are geometric Mx/Mz regardless of input convention.
/// Integration residuals are back-calculated minus reference, in the same frame.
/// </summary>
public sealed record ReferenceStressResult(
    string LoadingId,
    string? MeshContentHash,
    IReadOnlyList<NodalStressEntry> NodalStresses,
    double ReferenceAxialForceN,
    double ReferenceMomentXMxNmm,
    double ReferenceMomentZMzNmm,
    double BackCalculatedAxialForceN,
    double BackCalculatedMomentXMxNmm,
    double BackCalculatedMomentZMzNmm,
    double AxialForceIntegrationResidualN,
    double MomentXIntegrationResidualNmm,
    double MomentZIntegrationResidualNmm,
    IReadOnlyList<Diagnostic> Diagnostics);
