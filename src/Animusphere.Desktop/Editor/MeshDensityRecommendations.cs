using Animusphere.Cufsm.Contracts;

namespace Animusphere.Desktop.Editor;

internal sealed record MeshDensity(int Straight, int Corner, int Order);

/// <summary>
/// Uniform preset suggestions only. Presets have four free DOFs per node and longitudinal term.
/// An open path has one more node than its strips, while a closed loop reuses its first node.
/// The live mesh, including regional edits, is counted separately by SectionMeshBuilder.
/// </summary>
internal readonly record struct MeshDensityRecommendations(MeshDensity? Coarse, MeshDensity? Standard, MeshDensity? Fine)
{
    internal static MeshDensityRecommendations For(PresetSectionKind kind, bool rounded, int terms, int maxOrder)
    {
        if (terms <= 0)
            return default;

        var (flats, bends, open) = kind switch
        {
            PresetSectionKind.Channel => (3, 2, true),
            PresetSectionKind.LippedChannel => (5, 4, true),
            PresetSectionKind.RectangularTube or PresetSectionKind.RoundedCornerSquareTube => (4, 4, false),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        // Add one subdivision at a time. Keep the sharp lipped C suggestions within the
        // verified cFSM density range where possible. This is no guarantee of convergence.
        var choices = new List<MeshDensity>();
        int straight = 1, corner = rounded ? 1 : 0;
        while (true)
        {
            int nodes = flats * straight + bends * corner + (open ? 1 : 0);
            long order = 4L * terms * nodes;
            if (order > maxOrder || (kind == PresetSectionKind.LippedChannel && !rounded && straight > 6))
                break;

            choices.Add(new(straight, corner, (int)order));
            if (!rounded || straight < corner || (straight == corner && open))
                straight++;
            else
                corner++;
        }

        int count = choices.Count;
        if (count < 3)
            return new(choices.ElementAtOrDefault(0), choices.ElementAtOrDefault(1), null);

        // Space the buttons along the feasible refinement sequence, never repeating an option.
        int coarse = count / 2 - 1;
        int standard = 4 * count / 5 - 1;
        return new(choices[coarse], choices[standard], choices[^1]);
    }
}
