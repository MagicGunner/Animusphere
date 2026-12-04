namespace Animusphere.Cufsm.Engineering;

public enum MaterialModel
{
    IsotropicLinearElastic = 0,

    /// <summary>
    /// Reserved for upstream orthotropic cases or future verified multi-directional materials.
    /// </summary>
    OrthotropicLinearElastic = 1
}

/// <summary>
/// Immutable linear-elastic material definition.
/// Default steel uses E = 210000 MPa, nu = 0.3, derived G = E / (2 * (1 + nu)).
/// Upstream reference materials may preserve explicit (Ex, Ey, nuX, nuY, G) verbatim without silent rewriting.
/// </summary>
public sealed record MaterialDefinition
{
    public const double DefaultShearModulusConsistencyTolerance = 1e-6;

    private MaterialDefinition(
        string id,
        string name,
        MaterialModel model,
        double exMpa,
        double eyMpa,
        double nuX,
        double nuY,
        double shearModulusMpa,
        UnitSystemId unitSystem,
        string source,
        bool isShearModulusDerived,
        string? notes)
    {
        Id = id;
        Name = name;
        Model = model;
        ExMpa = exMpa;
        EyMpa = eyMpa;
        NuX = nuX;
        NuY = nuY;
        ShearModulusMpa = shearModulusMpa;
        UnitSystem = unitSystem;
        Source = source;
        IsShearModulusDerived = isShearModulusDerived;
        Notes = notes;
    }

    public string Id { get; }
    public string Name { get; }
    public MaterialModel Model { get; }
    public double ExMpa { get; }
    public double EyMpa { get; }
    public double NuX { get; }
    public double NuY { get; }
    public double ShearModulusMpa { get; }
    public UnitSystemId UnitSystem { get; }
    public string Source { get; }
    public bool IsShearModulusDerived { get; }
    public string? Notes { get; }

    public static double DeriveIsotropicShearModulus(double youngsModulus, double poissonsRatio)
    {
        ValidateIsotropicParameters(youngsModulus, poissonsRatio);
        return youngsModulus / (2.0 * (1.0 + poissonsRatio));
    }

    public static MaterialDefinition CreateDefaultSteel(string id = "steel-default", string name = "Default Isotropic Steel")
        => CreateIsotropic(
            id: id,
            name: name,
            youngsModulusMpa: ContractMetadata.DefaultSteelYoungsModulusMpa,
            poissonsRatio: ContractMetadata.DefaultSteelPoissonsRatio,
            source: "Animusphere canonical default steel (E = 210000 MPa, nu = 0.3)");

    public static MaterialDefinition CreateIsotropic(
        string id,
        string name,
        double youngsModulusMpa,
        double poissonsRatio,
        string source,
        double? explicitShearModulusMpa = null,
        double shearModulusRelativeTolerance = DefaultShearModulusConsistencyTolerance,
        string? notes = null)
    {
        RequireNonEmpty(id, nameof(id));
        RequireNonEmpty(name, nameof(name));
        RequireNonEmpty(source, nameof(source));
        ValidateIsotropicParameters(youngsModulusMpa, poissonsRatio);

        double derivedG = DeriveIsotropicShearModulus(youngsModulusMpa, poissonsRatio);
        double effectiveG;
        bool isDerived;

        if (explicitShearModulusMpa is double providedG)
        {
            UnitConverter.RequirePositiveFinite(providedG, nameof(explicitShearModulusMpa));
            UnitConverter.RequireFinite(shearModulusRelativeTolerance, nameof(shearModulusRelativeTolerance));
            if (shearModulusRelativeTolerance < 0.0)
            {
                throw new ArgumentOutOfRangeException(nameof(shearModulusRelativeTolerance), "Tolerance cannot be negative.");
            }

            double relativeDiff = Math.Abs(providedG - derivedG) / derivedG;
            if (relativeDiff > shearModulusRelativeTolerance)
            {
                throw new ArgumentException(
                    $"Provided isotropic shear modulus G={providedG} is inconsistent with E/(2*(1+nu))={derivedG} (relative diff {relativeDiff:E3} > {shearModulusRelativeTolerance:E3}). Use CreateUpstreamPreserved if preserving rounded upstream values intentionally.",
                    nameof(explicitShearModulusMpa));
            }

            effectiveG = providedG;
            isDerived = false;
        }
        else
        {
            effectiveG = derivedG;
            isDerived = true;
        }

        return new MaterialDefinition(
            id: id,
            name: name,
            model: MaterialModel.IsotropicLinearElastic,
            exMpa: youngsModulusMpa,
            eyMpa: youngsModulusMpa,
            nuX: poissonsRatio,
            nuY: poissonsRatio,
            shearModulusMpa: effectiveG,
            unitSystem: UnitSystemId.CanonicalMillimeterNewtonMpa,
            source: source,
            isShearModulusDerived: isDerived,
            notes: notes);
    }

    /// <summary>
    /// Preserves explicit upstream material constants verbatim without silently recalculating G
    /// (for example, CUFSM examples/batchcufsm5.m material 100: Ex=Ey=29500, nu=0.30, G=11346.15).
    /// </summary>
    public static MaterialDefinition CreateUpstreamPreserved(
        string id,
        string name,
        MaterialModel model,
        double ex,
        double ey,
        double nuX,
        double nuY,
        double shearModulus,
        string source,
        UnitSystemId unitSystem = UnitSystemId.UpstreamPreserved,
        string? notes = null)
    {
        RequireNonEmpty(id, nameof(id));
        RequireNonEmpty(name, nameof(name));
        RequireNonEmpty(source, nameof(source));
        UnitConverter.RequirePositiveFinite(ex, nameof(ex));
        UnitConverter.RequirePositiveFinite(ey, nameof(ey));
        UnitConverter.RequireFinite(nuX, nameof(nuX));
        UnitConverter.RequireFinite(nuY, nameof(nuY));
        UnitConverter.RequirePositiveFinite(shearModulus, nameof(shearModulus));

        if (nuX <= -1.0 || nuX >= 0.5)
        {
            throw new ArgumentOutOfRangeException(nameof(nuX), nuX, "Poisson's ratio nuX must lie in (-1, 0.5).");
        }

        if (nuY <= -1.0 || nuY >= 0.5)
        {
            throw new ArgumentOutOfRangeException(nameof(nuY), nuY, "Poisson's ratio nuY must lie in (-1, 0.5).");
        }

        return new MaterialDefinition(
            id: id,
            name: name,
            model: model,
            exMpa: ex,
            eyMpa: ey,
            nuX: nuX,
            nuY: nuY,
            shearModulusMpa: shearModulus,
            unitSystem: unitSystem,
            source: source,
            isShearModulusDerived: false,
            notes: notes);
    }

    private static void ValidateIsotropicParameters(double youngsModulus, double poissonsRatio)
    {
        UnitConverter.RequirePositiveFinite(youngsModulus, nameof(youngsModulus));
        UnitConverter.RequireFinite(poissonsRatio, nameof(poissonsRatio));

        if (poissonsRatio <= -1.0 || poissonsRatio >= 0.5)
        {
            throw new ArgumentOutOfRangeException(nameof(poissonsRatio), poissonsRatio, "Isotropic Poisson's ratio must satisfy -1 < nu < 0.5.");
        }
    }

    private static void RequireNonEmpty(string value, string paramName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("Value cannot be null or whitespace.", paramName);
        }
    }
}
