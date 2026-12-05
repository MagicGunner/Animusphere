namespace Animusphere.ModePreview3D.Rendering;

/// <summary>
/// Reusable per-pixel frame buffers (BGRA8888 color, 32-bit float Z-buffer, and 32-bit triangle ID buffer).
/// Avoids steady-state per-frame GC allocations during interactive orbit/pan/zoom and harmonic animation.
/// </summary>
public sealed class FrameBuffers
{
    public int Width { get; private set; }
    public int Height { get; private set; }

    public uint[] ColorBuffer { get; private set; } = [];
    public float[] DepthBuffer { get; private set; } = [];
    public int[] IdBuffer { get; private set; } = [];

    public void EnsureSize(int width, int height)
    {
        width = Math.Max(1, width);
        height = Math.Max(1, height);

        if (Width == width && Height == height && ColorBuffer.Length == width * height)
        {
            return;
        }

        Width = width;
        Height = height;
        int pixelCount = width * height;
        ColorBuffer = new uint[pixelCount];
        DepthBuffer = new float[pixelCount];
        IdBuffer = new int[pixelCount];
    }

    public static uint PackBgra(byte r, byte g, byte b, byte a = 255)
        => (uint)(b | (g << 8) | (r << 16) | (a << 24));
}
