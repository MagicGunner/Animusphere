using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Animusphere.Visualization3D.Prototype.Rendering;

/// <summary>
/// Deterministic, zero-external-dependency PNG encoder writing BGRA8888 framebuffers directly to RGBA PNG files.
/// Enables headless/automated screenshot export and unit testing without platform-specific image encoders.
/// </summary>
public static class PngWriter
{
    private static readonly byte[] PngSignature = [137, 80, 78, 71, 13, 10, 26, 10];
    private static readonly uint[] CrcTable = BuildCrcTable();

    public static void SaveBgra(string path, ReadOnlySpan<uint> bgraPixels, int width, int height)
    {
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        using var fs = File.Create(path);
        WriteBgra(fs, bgraPixels, width, height);
    }

    public static byte[] EncodeBgra(ReadOnlySpan<uint> bgraPixels, int width, int height)
    {
        using var ms = new MemoryStream(width * height / 2);
        WriteBgra(ms, bgraPixels, width, height);
        return ms.ToArray();
    }

    public static void WriteBgra(Stream output, ReadOnlySpan<uint> bgraPixels, int width, int height)
    {
        if (width <= 0 || height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "Image dimensions must be positive.");
        }
        if (bgraPixels.Length < width * height)
        {
            throw new ArgumentException("Pixel buffer is smaller than width * height.", nameof(bgraPixels));
        }

        output.Write(PngSignature);

        // IHDR chunk
        Span<byte> ihdr = stackalloc byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr[0..4], width);
        BinaryPrimitives.WriteInt32BigEndian(ihdr[4..8], height);
        ihdr[8] = 8; // bit depth
        ihdr[9] = 6; // color type RGBA
        ihdr[10] = 0; // compression deflate
        ihdr[11] = 0; // filter adaptive
        ihdr[12] = 0; // interlace none
        WriteChunk(output, "IHDR", ihdr);

        // Compress scanlines into IDAT using zlib stream
        using var idatStream = new MemoryStream();
        using (var zlib = new ZLibStream(idatStream, CompressionLevel.Fastest, leaveOpen: true))
        {
            var rowBytes = new byte[1 + width * 4];
            rowBytes[0] = 0; // Filter type 0 (None)

            for (int y = 0; y < height; y++)
            {
                int srcRow = y * width;
                int dst = 1;
                for (int x = 0; x < width; x++)
                {
                    uint bgra = bgraPixels[srcRow + x];
                    rowBytes[dst++] = (byte)((bgra >> 16) & 0xFF); // R
                    rowBytes[dst++] = (byte)((bgra >> 8) & 0xFF);  // G
                    rowBytes[dst++] = (byte)(bgra & 0xFF);         // B
                    rowBytes[dst++] = (byte)((bgra >> 24) & 0xFF); // A
                }
                zlib.Write(rowBytes, 0, rowBytes.Length);
            }
        }

        WriteChunk(output, "IDAT", idatStream.ToArray());
        WriteChunk(output, "IEND", ReadOnlySpan<byte>.Empty);
    }

    private static void WriteChunk(Stream output, string chunkType, ReadOnlySpan<byte> data)
    {
        Span<byte> lenBytes = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(lenBytes, data.Length);
        output.Write(lenBytes);

        Span<byte> typeBytes = stackalloc byte[4];
        Encoding.ASCII.GetBytes(chunkType, typeBytes);
        output.Write(typeBytes);

        if (!data.IsEmpty)
        {
            output.Write(data);
        }

        uint crc = ComputeCrc(typeBytes, data);
        Span<byte> crcBytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crcBytes, crc);
        output.Write(crcBytes);
    }

    private static uint ComputeCrc(ReadOnlySpan<byte> typeBytes, ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFF_FFFFu;
        foreach (byte b in typeBytes)
        {
            crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }
        foreach (byte b in data)
        {
            crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }
        return crc ^ 0xFFFF_FFFFu;
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            uint c = n;
            for (int k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB8_8320u ^ (c >> 1) : c >> 1;
            }
            table[n] = c;
        }
        return table;
    }
}
