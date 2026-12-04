namespace Animusphere.Visualization3D.Prototype.Rendering;

public enum ColorMapKind
{
    Turbo = 0,
    Viridis = 1,
    Coolwarm = 2
}

public enum DisplacementComponent
{
    Magnitude = 0,
    Ux = 1,
    Uy = 2,
    Uz = 3
}

/// <summary>
/// Precomputed 256-entry RGB lookup tables for structural displacement visualization.
/// </summary>
public static class ColorMap
{
    private static readonly (byte R, byte G, byte B)[] TurboLut = BuildLut(
        new (float T, byte R, byte G, byte B)[]
        {
            (0.00f, 48, 18, 59),
            (0.14f, 68, 84, 196),
            (0.28f, 42, 157, 244),
            (0.43f, 29, 212, 178),
            (0.57f, 122, 236, 94),
            (0.71f, 233, 212, 52),
            (0.86f, 251, 126, 33),
            (1.00f, 196, 36, 26)
        });

    private static readonly (byte R, byte G, byte B)[] ViridisLut = BuildLut(
        new (float T, byte R, byte G, byte B)[]
        {
            (0.00f, 68, 1, 84),
            (0.25f, 59, 82, 139),
            (0.50f, 33, 145, 140),
            (0.75f, 94, 201, 98),
            (1.00f, 253, 231, 37)
        });

    private static readonly (byte R, byte G, byte B)[] CoolwarmLut = BuildLut(
        new (float T, byte R, byte G, byte B)[]
        {
            (0.00f, 59, 76, 192),
            (0.25f, 122, 159, 249),
            (0.50f, 224, 224, 226),
            (0.75f, 244, 152, 122),
            (1.00f, 180, 4, 38)
        });

    public static (byte R, byte G, byte B)[] GetLut(ColorMapKind kind) => kind switch
    {
        ColorMapKind.Turbo => TurboLut,
        ColorMapKind.Viridis => ViridisLut,
        ColorMapKind.Coolwarm => CoolwarmLut,
        _ => TurboLut
    };

    public static (byte R, byte G, byte B) Sample(ColorMapKind kind, float t)
    {
        var lut = GetLut(kind);
        int idx = Math.Clamp((int)(t * 255f + 0.5f), 0, 255);
        return lut[idx];
    }

    private static (byte R, byte G, byte B)[] BuildLut((float T, byte R, byte G, byte B)[] stops)
    {
        var lut = new (byte R, byte G, byte B)[256];
        for (int i = 0; i < 256; i++)
        {
            float t = i / 255f;
            int seg = 0;
            while (seg < stops.Length - 2 && t > stops[seg + 1].T)
            {
                seg++;
            }

            var a = stops[seg];
            var b = stops[seg + 1];
            float localT = (t - a.T) / MathF.Max(b.T - a.T, 1e-6f);
            localT = Math.Clamp(localT, 0f, 1f);

            byte r = (byte)Math.Clamp((int)MathF.Round(a.R + (b.R - a.R) * localT), 0, 255);
            byte g = (byte)Math.Clamp((int)MathF.Round(a.G + (b.G - a.G) * localT), 0, 255);
            byte bl = (byte)Math.Clamp((int)MathF.Round(a.B + (b.B - a.B) * localT), 0, 255);
            lut[i] = (r, g, bl);
        }
        return lut;
    }
}
