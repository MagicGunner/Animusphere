using Animusphere.Cufsm.Engineering;

namespace Animusphere.Desktop.Editor;

public enum LengthDisplayUnit
{
    Millimeter = 0,
    Meter = 1
}

public enum ModulusDisplayUnit
{
    Megapascal = 0,
    Gigapascal = 1
}

public enum ForceDisplayUnit
{
    Kilonewton = 0,
    Newton = 1
}

public enum MomentDisplayUnit
{
    KilonewtonMeter = 0,
    NewtonMillimeter = 1
}

/// <summary>
/// Explicit UI boundary unit conversion helper. Internal canonical units are strictly
/// mm, N, MPa (N/mm^2), N*mm, and rad per docs/05-contracts.md.
/// </summary>
public static class EditorUnitConverter
{
    public const double MegapascalsPerGigapascal = 1_000.0;

    public static double ToCanonicalLengthMm(double value, LengthDisplayUnit unit)
    {
        UnitConverter.RequireFinite(value, nameof(value));
        return unit switch
        {
            LengthDisplayUnit.Millimeter => value,
            LengthDisplayUnit.Meter => UnitConverter.MetersToMillimeters(value),
            _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported length display unit.")
        };
    }

    public static double FromCanonicalLengthMm(double canonicalMm, LengthDisplayUnit unit)
    {
        UnitConverter.RequireFinite(canonicalMm, nameof(canonicalMm));
        return unit switch
        {
            LengthDisplayUnit.Millimeter => canonicalMm,
            LengthDisplayUnit.Meter => UnitConverter.MillimetersToMeters(canonicalMm),
            _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported length display unit.")
        };
    }

    public static string GetSymbol(LengthDisplayUnit unit) => unit switch
    {
        LengthDisplayUnit.Millimeter => "mm",
        LengthDisplayUnit.Meter => "m",
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported length display unit.")
    };

    public static double ToCanonicalModulusMpa(double value, ModulusDisplayUnit unit)
    {
        UnitConverter.RequireFinite(value, nameof(value));
        return unit switch
        {
            ModulusDisplayUnit.Megapascal => value,
            ModulusDisplayUnit.Gigapascal => value * MegapascalsPerGigapascal,
            _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported modulus display unit.")
        };
    }

    public static double FromCanonicalModulusMpa(double canonicalMpa, ModulusDisplayUnit unit)
    {
        UnitConverter.RequireFinite(canonicalMpa, nameof(canonicalMpa));
        return unit switch
        {
            ModulusDisplayUnit.Megapascal => canonicalMpa,
            ModulusDisplayUnit.Gigapascal => canonicalMpa / MegapascalsPerGigapascal,
            _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported modulus display unit.")
        };
    }

    public static string GetSymbol(ModulusDisplayUnit unit) => unit switch
    {
        ModulusDisplayUnit.Megapascal => "MPa",
        ModulusDisplayUnit.Gigapascal => "GPa",
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported modulus display unit.")
    };

    public static double ToCanonicalForceN(double value, ForceDisplayUnit unit)
    {
        UnitConverter.RequireFinite(value, nameof(value));
        return unit switch
        {
            ForceDisplayUnit.Kilonewton => UnitConverter.KilonewtonsToNewtons(value),
            ForceDisplayUnit.Newton => value,
            _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported force display unit.")
        };
    }

    public static double FromCanonicalForceN(double canonicalN, ForceDisplayUnit unit)
    {
        UnitConverter.RequireFinite(canonicalN, nameof(canonicalN));
        return unit switch
        {
            ForceDisplayUnit.Kilonewton => UnitConverter.NewtonsToKilonewtons(canonicalN),
            ForceDisplayUnit.Newton => canonicalN,
            _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported force display unit.")
        };
    }

    public static string GetSymbol(ForceDisplayUnit unit) => unit switch
    {
        ForceDisplayUnit.Kilonewton => "kN",
        ForceDisplayUnit.Newton => "N",
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported force display unit.")
    };

    public static double ToCanonicalMomentNmm(double value, MomentDisplayUnit unit)
    {
        UnitConverter.RequireFinite(value, nameof(value));
        return unit switch
        {
            MomentDisplayUnit.KilonewtonMeter => UnitConverter.KilonewtonMetersToNewtonMillimeters(value),
            MomentDisplayUnit.NewtonMillimeter => value,
            _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported moment display unit.")
        };
    }

    public static double FromCanonicalMomentNmm(double canonicalNmm, MomentDisplayUnit unit)
    {
        UnitConverter.RequireFinite(canonicalNmm, nameof(canonicalNmm));
        return unit switch
        {
            MomentDisplayUnit.KilonewtonMeter => UnitConverter.NewtonMillimetersToKilonewtonMeters(canonicalNmm),
            MomentDisplayUnit.NewtonMillimeter => canonicalNmm,
            _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported moment display unit.")
        };
    }

    public static string GetSymbol(MomentDisplayUnit unit) => unit switch
    {
        MomentDisplayUnit.KilonewtonMeter => "kN·m",
        MomentDisplayUnit.NewtonMillimeter => "N·mm",
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported moment display unit.")
    };
}
