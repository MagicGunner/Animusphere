using Animusphere.Cufsm.Engineering;

namespace Animusphere.Cufsm.Contracts;

/// <summary>
/// In-memory A-01-R companion. The geometric result owns N, Mx/Mz, stresses
/// and their residuals. Principal moments use the same centroid and strong axis.
/// A missing companion means no principal result. Never persist it in schema 1.0.0.
/// </summary>
internal sealed record PrincipalAxisResultants
{
    public PrincipalAxisResultants(
        ReferenceStressResult geometric,
        SectionPropertiesResult section,
        MomentAxisConvention inputAxes,
        double referenceMomentM11Nmm,
        double referenceMomentM22Nmm,
        double backCalculatedMomentM11Nmm,
        double backCalculatedMomentM22Nmm)
    {
        ArgumentNullException.ThrowIfNull(geometric);
        ArgumentNullException.ThrowIfNull(section);
        if (!Enum.IsDefined(inputAxes))
            throw new ArgumentOutOfRangeException(nameof(inputAxes));
        if (!string.Equals(geometric.MeshContentHash, section.MeshContentHash, StringComparison.Ordinal))
            throw new ArgumentException("Mesh hashes differ.", nameof(section));
        if (!section.TryGetPrincipalAxisAngle(out AngleRad angle) || section.PrincipalI2Mm4 <= 0)
            throw new ArgumentException("A unique principal axis and positive inertias are required.", nameof(section));

        Geometric = geometric;
        InputAxes = inputAxes;
        Angle = angle;
        ReferenceMomentM11Nmm = UnitConverter.RequireFinite(referenceMomentM11Nmm, nameof(referenceMomentM11Nmm));
        ReferenceMomentM22Nmm = UnitConverter.RequireFinite(referenceMomentM22Nmm, nameof(referenceMomentM22Nmm));
        BackCalculatedMomentM11Nmm = UnitConverter.RequireFinite(backCalculatedMomentM11Nmm, nameof(backCalculatedMomentM11Nmm));
        BackCalculatedMomentM22Nmm = UnitConverter.RequireFinite(backCalculatedMomentM22Nmm, nameof(backCalculatedMomentM22Nmm));
        Moment11IntegrationResidualNmm = UnitConverter.RequireFinite(
            backCalculatedMomentM11Nmm - referenceMomentM11Nmm, nameof(backCalculatedMomentM11Nmm));
        Moment22IntegrationResidualNmm = UnitConverter.RequireFinite(
            backCalculatedMomentM22Nmm - referenceMomentM22Nmm, nameof(backCalculatedMomentM22Nmm));
    }

    public ReferenceStressResult Geometric { get; }
    public MomentAxisConvention InputAxes { get; }
    public AngleRad Angle { get; }
    public double ReferenceMomentM11Nmm { get; }
    public double ReferenceMomentM22Nmm { get; }
    public double BackCalculatedMomentM11Nmm { get; }
    public double BackCalculatedMomentM22Nmm { get; }
    public double Moment11IntegrationResidualNmm { get; }
    public double Moment22IntegrationResidualNmm { get; }
}
