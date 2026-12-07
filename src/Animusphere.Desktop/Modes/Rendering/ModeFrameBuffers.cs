namespace Animusphere.Desktop.Modes.Rendering;

/// <summary>
/// Reusable per-pixel frame buffers (BGRA8888 stored as <see cref="int"/> for safe <c>Marshal.Copy</c>
/// without unsafe blocks, 32-bit float Z-buffer, and 32-bit triangle ID buffer).
/// </summary>
public sealed class ModeFrameBuffers
{
    public int Width { get; private set; }
    public int Height { get; private set; }

    public int[] ColorBuffer { get; private set; } = [];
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
        int pixelCount = checked(width * height);
        ColorBuffer = new int[pixelCount];
        DepthBuffer = new float[pixelCount];
        IdBuffer = new int[pixelCount];
    }

    public void Clear(int bgraColor)
    {
        Array.Fill(ColorBuffer, bgraColor);
        Array.Fill(DepthBuffer, 1.0f);
        Array.Fill(IdBuffer, -1);
    }

    public static int PackBgra(byte r, byte g, byte b, byte a = 255)
        => unchecked((int)((uint)b | ((uint)g << 8) | ((uint)r << 16) | ((uint)a << 24)));
}
