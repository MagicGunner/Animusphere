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

        bool octagon = kind is PresetSectionKind.RegularOctagonalTube or PresetSectionKind.ChamferedOctagonalTube;
        if (octagon && terms == 1 && maxOrder >= 224)
        {
            // Prefer resolving the eight flats. Compare alternate 5/2 vs 4/3 meshes manually.
            static MeshDensity Choice(int ns, int nr) => new(ns, nr, 4 * 8 * (ns + nr));
            return rounded
                ? new(Choice(3, 2), Choice(4, 2), Choice(5, 2))
                : new(Choice(3, 0), Choice(4, 0), Choice(6, 0));
        }

        var (flats, bends, open) = kind switch
        {
            PresetSectionKind.RegularOctagonalTube or PresetSectionKind.ChamferedOctagonalTube => (8, 8, false),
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
