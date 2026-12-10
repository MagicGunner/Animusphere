using Animusphere.Cufsm.Contracts;

namespace Animusphere.Desktop.Batch;

public static class BatchInputRange
{
    /// <summary>
    /// Freezes each preset/thickness and physical length on the caller's thread before queueing.
    /// The editor freeze delegate supplies unique case IDs and recalculates mesh, loading and fingerprint.
    /// </summary>
    public static BatchAnalysisRequest Members<T>(
        IReadOnlyList<T> sectionVariants,
        IReadOnlyList<double> memberLengthsMm,
        Func<T, double, AnalysisInput> freeze)
    {
        ArgumentNullException.ThrowIfNull(sectionVariants);
        ArgumentNullException.ThrowIfNull(memberLengthsMm);
        ArgumentNullException.ThrowIfNull(freeze);
        if (memberLengthsMm.Count == 0 || memberLengthsMm.Any(length => !double.IsFinite(length) || length <= 0) ||
            memberLengthsMm.Distinct().Count() != memberLengthsMm.Count)
            throw new ArgumentException("Provide distinct positive physical member lengths in mm.", nameof(memberLengthsMm));

        var inputs = new List<AnalysisInput>();
        foreach (var variant in sectionVariants)
        {
            foreach (double length in memberLengthsMm)
            {
                var input = freeze(variant, length);
                if (input?.MemberAnalysis?.MemberLengthMm != length || string.IsNullOrWhiteSpace(input.InputHash))
                    throw new InvalidOperationException("The frozen input must identify the requested physical member length.");
                inputs.Add(input);
            }
        }

        return new BatchAnalysisRequest(inputs);
    }
    /// <summary>Produces a closed, evenly spaced positive range in mm. Use for thickness or physical length.</summary>
    public static IReadOnlyList<double> LinearMillimeters(double first, double last, int count)
    {
        if (!double.IsFinite(first) || !double.IsFinite(last) || first <= 0 || last < first ||
            count < 1 || (count == 1 ? first != last : first == last))
            throw new ArgumentException("Range endpoints and sample count must define ascending positive values in mm.");

        var values = new double[count];
        values[0] = first;
        for (int i = 1; i < count; i++)
        {
            values[i] = i == count - 1 ? last : first + (last - first) * ((double)i / (count - 1));
            if (values[i] <= values[i - 1])
                throw new ArgumentException("Range samples are indistinguishable at double precision.");
        }

        return Array.AsReadOnly(values);
    }
}
