using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;

namespace Animusphere.Cufsm.Longitudinal;

/// <summary>
/// Validated longitudinal expansion specification that strictly separates Signature Curve
/// half-wavelength analysis (S-S, m = [1]) from General Boundary Conditions physical member length
/// analysis (S-S, C-C, or S-C with an arbitrary strictly ascending positive integer term set).
/// </summary>
public sealed record LongitudinalExpansionSpec
{
    private static readonly IReadOnlyList<int> FixedSingleTerm = Array.AsReadOnly(new[] { 1 });

    private LongitudinalExpansionSpec(
        LengthParameterKind lengthKind,
        double lengthMm,
        EndConditionKind endCondition,
        IReadOnlyList<int> terms)
    {
        LengthKind = lengthKind;
        LengthMm = lengthMm;
        EndCondition = endCondition;
        Terms = terms;
    }

    /// <summary>Distinguishes Signature Curve half-wavelength from physical member length.</summary>
    public LengthParameterKind LengthKind { get; }

    /// <summary>Half-wavelength a or physical member length L in millimeters (mm).</summary>
    public double LengthMm { get; }

    /// <summary>Longitudinal end boundary condition (S-S, C-C, or S-C).</summary>
    public EndConditionKind EndCondition { get; }

    /// <summary>Strictly ascending positive integer longitudinal term numbers (m >= 1).</summary>
    public IReadOnlyList<int> Terms { get; }

    /// <summary>
    /// Creates a Signature Curve expansion specification at a single half-wavelength a (mm),
    /// fixed to Simply Supported (S-S) with single longitudinal term m = [1].
    /// </summary>
    public static LongitudinalExpansionSpec ForHalfWavelength(double halfWavelengthMm)
    {
        double a = UnitConverter.RequirePositiveFinite(halfWavelengthMm, nameof(halfWavelengthMm));
        return new LongitudinalExpansionSpec(
            LengthParameterKind.HalfWavelength,
            a,
            EndConditionKind.SimplySupported,
            FixedSingleTerm);
    }

    /// <summary>
    /// Creates a General Boundary Conditions expansion specification at a physical member length L (mm)
    /// for one of the three v1 end conditions and a strictly ascending positive integer term set.
    /// </summary>
    public static LongitudinalExpansionSpec ForPhysicalMember(
        double memberLengthMm,
        EndConditionKind endCondition,
        IReadOnlyList<int> longitudinalTerms)
    {
        double lengthMm = UnitConverter.RequirePositiveFinite(memberLengthMm, nameof(memberLengthMm));
        if (!Enum.IsDefined(endCondition))
        {
            throw new ArgumentOutOfRangeException(nameof(endCondition), endCondition, "Unsupported end condition for v1.");
        }

        int[] validatedTerms = ValidateOrderedTerms(longitudinalTerms, nameof(longitudinalTerms));
        return new LongitudinalExpansionSpec(
            LengthParameterKind.PhysicalMemberLength,
            lengthMm,
            endCondition,
            Array.AsReadOnly(validatedTerms));
    }

    /// <summary>
    /// Creates a specification from a frozen <see cref="SignatureSweepSpecification"/> at the given point index.
    /// </summary>
    public static LongitudinalExpansionSpec FromSignatureSweep(
        SignatureSweepSpecification specification,
        int pointIndex)
    {
        ArgumentNullException.ThrowIfNull(specification);
        if ((uint)pointIndex >= (uint)specification.HalfWavelengthsMm.Count)
        {
            throw new ArgumentOutOfRangeException(
                nameof(pointIndex),
                pointIndex,
                $"Half-wavelength index must be in [0, {specification.HalfWavelengthsMm.Count - 1}].");
        }

        return ForHalfWavelength(specification.HalfWavelengthsMm[pointIndex]);
    }

    /// <summary>
    /// Creates a specification from a frozen <see cref="MemberAnalysisSpecification"/>.
    /// </summary>
    public static LongitudinalExpansionSpec FromMemberAnalysis(MemberAnalysisSpecification specification)
    {
        ArgumentNullException.ThrowIfNull(specification);
        return ForPhysicalMember(
            specification.MemberLengthMm,
            specification.EndCondition,
            specification.LongitudinalTerms);
    }

    /// <summary>
    /// Creates an expansion specification after enforcing the strict separation rule between
    /// <see cref="LengthParameterKind.HalfWavelength"/> and <see cref="LengthParameterKind.PhysicalMemberLength"/>.
    /// </summary>
    public static LongitudinalExpansionSpec Create(
        LengthParameterKind lengthKind,
        double lengthMm,
        EndConditionKind endCondition,
        IReadOnlyList<int> longitudinalTerms)
    {
        if (!Enum.IsDefined(lengthKind))
        {
            throw new ArgumentOutOfRangeException(nameof(lengthKind), lengthKind, "Unknown length parameter kind.");
        }

        if (!Enum.IsDefined(endCondition))
        {
            throw new ArgumentOutOfRangeException(nameof(endCondition), endCondition, "Unsupported end condition for v1.");
        }

        int[] validatedTerms = ValidateOrderedTerms(longitudinalTerms, nameof(longitudinalTerms));
        if (lengthKind == LengthParameterKind.HalfWavelength)
        {
            if (endCondition != EndConditionKind.SimplySupported ||
                validatedTerms.Length != 1 ||
                validatedTerms[0] != 1)
            {
                throw new ArgumentException(
                    "Half-wavelength expansion requires EndConditionKind.SimplySupported and single term m = [1].",
                    nameof(lengthKind));
            }

            return ForHalfWavelength(lengthMm);
        }

        return new LongitudinalExpansionSpec(
            LengthParameterKind.PhysicalMemberLength,
            UnitConverter.RequirePositiveFinite(lengthMm, nameof(lengthMm)),
            endCondition,
            Array.AsReadOnly(validatedTerms));
    }

    /// <summary>
    /// Normalizes a raw longitudinal term list following upstream <c>analysis/msort.m</c>
    /// (cufsm-git @ ab449cef8d05bb489df591d2e5b4e74571a793f5): removes zero entries, removes duplicates,
    /// and sorts strictly ascending. Negative term numbers are rejected explicitly.
    /// </summary>
    public static IReadOnlyList<int> CanonicalizeLikeUpstreamMsort(IEnumerable<int> rawTerms)
    {
        ArgumentNullException.ThrowIfNull(rawTerms);

        var unique = new SortedSet<int>();
        foreach (int term in rawTerms)
        {
            if (term < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(rawTerms),
                    term,
                    "Longitudinal term numbers cannot be negative.");
            }

            if (term > 0)
            {
                unique.Add(term);
            }
        }

        if (unique.Count == 0)
        {
            throw new ArgumentException(
                "At least one positive longitudinal term (m >= 1) is required after cleaning.",
                nameof(rawTerms));
        }

        return Array.AsReadOnly(unique.ToArray());
    }

    /// <summary>
    /// Validates that <paramref name="longitudinalTerms"/> is non-empty, strictly positive, and strictly ascending.
    /// </summary>
    internal static int[] ValidateOrderedTerms(IReadOnlyList<int> longitudinalTerms, string paramName)
    {
        ArgumentNullException.ThrowIfNull(longitudinalTerms, paramName);
        if (longitudinalTerms.Count == 0)
        {
            throw new ArgumentException("At least one positive longitudinal term is required.", paramName);
        }

        var copy = new int[longitudinalTerms.Count];
        int previous = 0;
        for (int i = 0; i < longitudinalTerms.Count; i++)
        {
            int m = longitudinalTerms[i];
            if (m <= 0)
            {
                throw new ArgumentOutOfRangeException(paramName, m, "Longitudinal term numbers must be >= 1.");
            }

            if (i > 0 && m <= previous)
            {
                throw new ArgumentException(
                    $"Longitudinal terms must be strictly ascending without duplicates (found {m} after {previous}).",
                    paramName);
            }

            copy[i] = m;
            previous = m;
        }

        return copy;
    }
}
