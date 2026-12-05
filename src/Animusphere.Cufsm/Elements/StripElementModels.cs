using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Longitudinal;
using Animusphere.Cufsm.Reconstruction;

namespace Animusphere.Cufsm.Elements;

/// <summary>
/// Precomputed thin-plate membrane and flexural constitutive constants for a single finite strip
/// matching upstream <c>analysis/klocal.m</c> lines 27-32
/// (<c>cufsm-git @ ab449cef8d05bb489df591d2e5b4e74571a793f5</c>).
/// <para>
/// In canonical units (N, mm, MPa = N/mm^2):
/// E1, E2, G are in MPa (N/mm^2); Dx, Dy, D1, Dxy are in N*mm; ThicknessMm is in mm.
/// </para>
/// </summary>
public readonly record struct StripConstitutiveConstants(
    double Ex,
    double Ey,
    double NuX,
    double NuY,
    double G,
    double Thickness,
    double E1,
    double E2,
    double Dx,
    double Dy,
    double D1,
    double Dxy)
{
    public static StripConstitutiveConstants FromMaterial(MaterialDefinition material, double thickness)
    {
        ArgumentNullException.ThrowIfNull(material);
        double t = UnitConverter.RequirePositiveFinite(thickness, nameof(thickness));

        double ex = UnitConverter.RequirePositiveFinite(material.ExMpa, nameof(material));
        double ey = UnitConverter.RequirePositiveFinite(material.EyMpa, nameof(material));
        double nuX = UnitConverter.RequireFinite(material.NuX, nameof(material));
        double nuY = UnitConverter.RequireFinite(material.NuY, nameof(material));
        double g = UnitConverter.RequirePositiveFinite(material.ShearModulusMpa, nameof(material));

        double denom = 1.0 - (nuX * nuY);
        if (!double.IsFinite(denom) || denom <= 0.0)
        {
            throw new ArgumentException(
                $"Invalid Poisson's ratio product nuX * nuY = {nuX * nuY} (1 - nuX*nuY must be positive).",
                nameof(material));
        }

        double e1 = ex / denom;
        double e2 = ey / denom;
        double t3Over12 = (t * t * t) / 12.0;
        double dx = e1 * t3Over12;
        double dy = e2 * t3Over12;
        double d1 = nuX * e2 * t3Over12;
        double dxy = g * t3Over12;

        return new StripConstitutiveConstants(
            Ex: ex,
            Ey: ey,
            NuX: nuX,
            NuY: nuY,
            G: g,
            Thickness: t,
            E1: e1,
            E2: e2,
            Dx: dx,
            Dy: dy,
            D1: d1,
            Dxy: dxy);
    }
}

/// <summary>
/// Directed finite strip geometric attributes derived from a <see cref="SectionMesh"/> strip,
/// aligned with <see cref="StripLocalFrame"/> and upstream <c>analysis/elemprop.m</c>.
/// </summary>
public readonly record struct StripElementGeometry(
    int StripIndex,
    int StripId,
    int StartNodeIndex,
    int EndNodeIndex,
    int StartNodeId,
    int EndNodeId,
    double WidthMm,
    double ThicknessMm,
    double CosAlpha,
    double SinAlpha,
    double OrientationAngleRad,
    string MaterialId,
    string RegionId,
    SectionRegionKind RegionKind)
{
    public static StripElementGeometry FromMesh(SectionMesh mesh, int stripIndex)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        StripLocalFrame frame = StripLocalFrame.FromMesh(mesh, stripIndex);
        SectionStrip strip = mesh.Strips[stripIndex];

        return new StripElementGeometry(
            StripIndex: stripIndex,
            StripId: strip.Id,
            StartNodeIndex: frame.StartNodeIndex,
            EndNodeIndex: frame.EndNodeIndex,
            StartNodeId: strip.StartNodeId,
            EndNodeId: strip.EndNodeId,
            WidthMm: frame.WidthMm,
            ThicknessMm: strip.ThicknessMm,
            CosAlpha: frame.CosAlpha,
            SinAlpha: frame.SinAlpha,
            OrientationAngleRad: frame.OrientationAngleRad,
            MaterialId: strip.MaterialId,
            RegionId: strip.RegionId,
            RegionKind: strip.RegionKind);
    }
}

/// <summary>
/// Complete local and transformed global element matrices for a single finite strip across all
/// longitudinal terms in <see cref="Expansion"/>.
/// <para>
/// DOF order per longitudinal term slot t in [0..p-1] (8 DOFs per term):
/// local:  [u1, v1, u2, v2, w1, r1, w2, r2]
/// global: [U1, V1, U2, V2, W1, R1, W2, R2]
/// </para>
/// </summary>
public sealed record StripElementMatrices(
    StripElementGeometry Geometry,
    LongitudinalExpansionSpec Expansion,
    double StartTractionNPerMm,
    double EndTractionNPerMm,
    DenseMatrixBuffer LocalElasticStiffness,
    DenseMatrixBuffer LocalGeometricStiffness,
    DenseMatrixBuffer GlobalElasticStiffness,
    DenseMatrixBuffer GlobalGeometricStiffness,
    MatrixSymmetryMetrics LocalElasticSymmetry,
    MatrixSymmetryMetrics LocalGeometricSymmetry,
    MatrixSymmetryMetrics GlobalElasticSymmetry,
    MatrixSymmetryMetrics GlobalGeometricSymmetry,
    string MethodVersion,
    string UpstreamReference);
