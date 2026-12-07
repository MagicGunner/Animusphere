using Animusphere.Cufsm.Engineering;

namespace Animusphere.Cufsm.Loading;

/// <summary>
/// Strongly-typed (<see cref="AngleRad"/>) orthogonal transformations between centroidal geometric axes (x, z)
/// and centroidal principal axes (1, 2), following A-01 right-handed conventions:
/// <c>R(theta) = [[cos(theta), sin(theta)], [-sin(theta), cos(theta)]]</c>.
/// Never accepts raw <see cref="double"/> angles and never divides by <c>cos(theta)</c>.
/// </summary>
internal static class MomentAxisTransformer
{
    /// <summary>
    /// Projects centroid-relative geometric coordinates <c>(x - xc, z - zc)</c> (mm) into
    /// strong/weak principal coordinates <c>(x1, z2)</c> (mm).
    /// </summary>
    public static (double X1Mm, double Z2Mm) CentroidalToPrincipalCoordinates(
        double relativeXMm,
        double relativeZMm,
        AngleRad principalAxisAngle)
    {
        double rx = UnitConverter.RequireFinite(relativeXMm, nameof(relativeXMm));
        double rz = UnitConverter.RequireFinite(relativeZMm, nameof(relativeZMm));
        double theta = UnitConverter.RequireFinite(principalAxisAngle.Value, nameof(principalAxisAngle));

        (double s, double c) = Math.SinCos(theta);
        double x1 = (c * rx) + (s * rz);
        double z2 = (-s * rx) + (c * rz);
        return (NormalizeZero(x1), NormalizeZero(z2));
    }

    /// <summary>
    /// Projects centroidal geometric bending moments <c>(Mx, Mz)</c> (N*mm) into
    /// principal bending moments <c>(M11, M22) = R(theta) * [Mx; Mz]</c> (N*mm).
    /// </summary>
    public static (double MomentM11Nmm, double MomentM22Nmm) GeometricToPrincipalMoments(
        double momentXMxNmm,
        double momentZMzNmm,
        AngleRad principalAxisAngle)
    {
        double mx = UnitConverter.RequireFinite(momentXMxNmm, nameof(momentXMxNmm));
        double mz = UnitConverter.RequireFinite(momentZMzNmm, nameof(momentZMzNmm));
        double theta = UnitConverter.RequireFinite(principalAxisAngle.Value, nameof(principalAxisAngle));

        (double s, double c) = Math.SinCos(theta);
        double m11 = (c * mx) + (s * mz);
        double m22 = (-s * mx) + (c * mz);
        return (NormalizeZero(m11), NormalizeZero(m22));
    }

    /// <summary>
    /// Rotates principal bending moments <c>(M11, M22)</c> (N*mm) back into
    /// centroidal geometric bending moments <c>(Mx, Mz) = R(theta)^T * [M11; M22]</c> (N*mm).
    /// </summary>
    public static (double MomentXMxNmm, double MomentZMzNmm) PrincipalToGeometricMoments(
        double momentM11Nmm,
        double momentM22Nmm,
        AngleRad principalAxisAngle)
    {
        double m11 = UnitConverter.RequireFinite(momentM11Nmm, nameof(momentM11Nmm));
        double m22 = UnitConverter.RequireFinite(momentM22Nmm, nameof(momentM22Nmm));
        double theta = UnitConverter.RequireFinite(principalAxisAngle.Value, nameof(principalAxisAngle));

        (double s, double c) = Math.SinCos(theta);
        double mx = (c * m11) - (s * m22);
        double mz = (s * m11) + (c * m22);
        return (NormalizeZero(mx), NormalizeZero(mz));
    }

    private static double NormalizeZero(double value) => value == 0.0 ? 0.0 : value;
}
