namespace Animusphere.Visualization3D.Prototype.Rendering;

/// <summary>
/// Reusable per-pixel frame buffers (BGRA8888 color, 32-bit float Z-buffer, and 32-bit triangle ID buffer).
/// Avoids per-frame GC allocations during interactive orbiting and buckling animation.
/// </summary>
public sealed class FrameBuffers
{
    public int Width { get; private set; }
    public int Height { get; private set; }

    /// <summary>
    /// Packed BGRA8888 pixels (B in bits 0..7, G in 8..15, R in 16..23, A in 24..31),
    /// directly compatible with Avalonia PixelFormat.Bgra8888 on little-endian x64 & ARM64.
    /// </summary>
    public uint[] ColorBuffer { get; private set; } = Array.Empty<uint>();

    /// <summary>
    /// Per-pixel normalized depth in [0, 1]; smaller value is closer to camera.
    /// </summary>
    public float[] DepthBuffer { get; private set; } = Array.Empty<float>();

    /// <summary>
    /// Per-pixel triangle index (-1 when background).
    /// </summary>
    public int[] IdBuffer { get; private set; } = Array.Empty<int>();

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
