namespace Animusphere.Cufsm.Engineering;

public static class CanonicalUnits
{
    public const string Length = "mm";
    public const string Area = "mm^2";
    public const string MomentOfInertia = "mm^4";
    public const string TorsionConstant = "mm^4";
    public const string WarpingConstant = "mm^6";
    public const string Force = "N";
    public const string Moment = "N*mm";
    public const string Stress = "MPa";
    public const string TractionPerLength = "N/mm";
    public const string Angle = "rad";
    public const string Dimensionless = "1";
}

public enum UnitSystemId
{
    /// <summary>
    /// Internal Animusphere canonical units: mm, N, MPa (N/mm^2), N*mm, rad.
    /// </summary>
    CanonicalMillimeterNewtonMpa = 0,

    /// <summary>
    /// Upstream reference units preserved verbatim for benchmark traceability (e.g., batchcufsm5.m).
    /// </summary>
    UpstreamPreserved = 1
}

public static class UnitConverter
{
    public const double NewtonsPerKilonewton = 1_000.0;
    public const double NewtonMillimetersPerKilonewtonMeter = 1_000_000.0;
    public const double MillimetersPerMeter = 1_000.0;
    public const double RadiansPerDegree = Math.PI / 180.0;
    public const double DegreesPerRadian = 180.0 / Math.PI;

    public static double KilonewtonsToNewtons(double kilonewtons)
        => RequireFinite(kilonewtons, nameof(kilonewtons)) * NewtonsPerKilonewton;

    public static double NewtonsToKilonewtons(double newtons)
        => RequireFinite(newtons, nameof(newtons)) / NewtonsPerKilonewton;

    public static double KilonewtonMetersToNewtonMillimeters(double kilonewtonMeters)
        => RequireFinite(kilonewtonMeters, nameof(kilonewtonMeters)) * NewtonMillimetersPerKilonewtonMeter;

    public static double NewtonMillimetersToKilonewtonMeters(double newtonMillimeters)
        => RequireFinite(newtonMillimeters, nameof(newtonMillimeters)) / NewtonMillimetersPerKilonewtonMeter;

    public static double MetersToMillimeters(double meters)
        => RequireFinite(meters, nameof(meters)) * MillimetersPerMeter;

    public static double MillimetersToMeters(double millimeters)
        => RequireFinite(millimeters, nameof(millimeters)) / MillimetersPerMeter;

    public static double DegreesToRadians(double degrees)
        => RequireFinite(degrees, nameof(degrees)) * RadiansPerDegree;

    public static double RadiansToDegrees(double radians)
        => RequireFinite(radians, nameof(radians)) * DegreesPerRadian;

    public static double RequireFinite(double value, string paramName)
    {
        if (!double.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(paramName, value, "Value must be finite.");
        }

        return value;
    }

    public static double RequirePositiveFinite(double value, string paramName)
    {
        if (!double.IsFinite(value) || value <= 0.0)
        {
            throw new ArgumentOutOfRangeException(paramName, value, "Value must be strictly positive and finite.");
        }

        return value;
    }
}

public readonly record struct LengthMm
{
    public LengthMm(double value)
    {
        Value = UnitConverter.RequireFinite(value, nameof(value));
    }

    public double Value { get; }

    public static LengthMm FromPositive(double value, string paramName = "value")
        => new(UnitConverter.RequirePositiveFinite(value, paramName));

    public static LengthMm FromMeters(double meters)
        => new(UnitConverter.MetersToMillimeters(meters));

    public double ToMeters() => UnitConverter.MillimetersToMeters(Value);
}

public readonly record struct ForceN
{
    public ForceN(double value)
    {
        Value = UnitConverter.RequireFinite(value, nameof(value));
    }

    public double Value { get; }

    public static ForceN FromKilonewtons(double kilonewtons)
        => new(UnitConverter.KilonewtonsToNewtons(kilonewtons));

    public double ToKilonewtons() => UnitConverter.NewtonsToKilonewtons(Value);
}

public readonly record struct MomentNmm
{
    public MomentNmm(double value)
    {
        Value = UnitConverter.RequireFinite(value, nameof(value));
    }

    public double Value { get; }

    public static MomentNmm FromKilonewtonMeters(double kilonewtonMeters)
        => new(UnitConverter.KilonewtonMetersToNewtonMillimeters(kilonewtonMeters));

    public double ToKilonewtonMeters() => UnitConverter.NewtonMillimetersToKilonewtonMeters(Value);
}

public readonly record struct StressMpa
{
    public StressMpa(double value)
    {
        Value = UnitConverter.RequireFinite(value, nameof(value));
    }

    public double Value { get; }
}

public readonly record struct AngleRad
{
    public AngleRad(double value)
    {
        Value = UnitConverter.RequireFinite(value, nameof(value));
    }

    public double Value { get; }

    public static AngleRad FromDegrees(double degrees)
        => new(UnitConverter.DegreesToRadians(degrees));

    public double ToDegrees() => UnitConverter.RadiansToDegrees(Value);
}

public readonly record struct Point2DMm
{
    public Point2DMm(double xMm, double zMm)
    {
        XMm = UnitConverter.RequireFinite(xMm, nameof(xMm));
        ZMm = UnitConverter.RequireFinite(zMm, nameof(zMm));
    }

    public double XMm { get; }
    public double ZMm { get; }
}

public readonly record struct Point3DMm
{
    public Point3DMm(double xMm, double yMm, double zMm)
    {
        XMm = UnitConverter.RequireFinite(xMm, nameof(xMm));
        YMm = UnitConverter.RequireFinite(yMm, nameof(yMm));
        ZMm = UnitConverter.RequireFinite(zMm, nameof(zMm));
    }

    public double XMm { get; }
    public double YMm { get; }
    public double ZMm { get; }
}

public readonly record struct Vector3D
{
    public Vector3D(double x, double y, double z)
    {
        X = UnitConverter.RequireFinite(x, nameof(x));
        Y = UnitConverter.RequireFinite(y, nameof(y));
        Z = UnitConverter.RequireFinite(z, nameof(z));
    }

    public double X { get; }
    public double Y { get; }
    public double Z { get; }
}
