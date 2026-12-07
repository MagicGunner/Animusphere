using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Animusphere.Experiments.G3;

/// <summary>
/// Pure-C# .NET 10 MATLAB v5 .mat reader supporting miMATRIX (14) and miCOMPRESSED (15).
/// Enables 100% offline reading of G2 archived 179 pairs (`in/*.mat`) without Python or MATLAB.
/// </summary>
public static class MatV5Reader
{
    private const int MiInt8 = 1;
    private const int MiUInt8 = 2;
    private const int MiInt16 = 3;
    private const int MiUInt16 = 4;
    private const int MiInt32 = 5;
    private const int MiUInt32 = 6;
    private const int MiSingle = 7;
    private const int MiDouble = 9;
    private const int MiInt64 = 12;
    private const int MiUInt64 = 13;
    private const int MiMatrix = 14;
    private const int MiCompressed = 15;

    public sealed record MatArray(string Name, int Rows, int Cols, double[,] Values);

    public static (double[,] K, double[,] G, int RequestCount) ReadBlindPencilFromMat(string path)
    {
        var dict = ReadNumericArrays(path, allowedNames: ["K", "G", "count"]);
        if (!dict.TryGetValue("K", out var kArr) || !dict.TryGetValue("G", out var gArr) || !dict.TryGetValue("count", out var cArr))
            throw new InvalidDataException($"MAT file '{path}' missing required K, G, or count fields.");

        int req = (int)Math.Round(cArr.Values[0, 0]);
        return (kArr.Values, gArr.Values, req);
    }

    public static Dictionary<string, MatArray> ReadNumericArrays(string path, HashSet<string>? allowedNames = null)
    {
        byte[] file = File.ReadAllBytes(path);
        if (file.Length < 128)
            throw new InvalidDataException($"MAT file too short: '{path}'.");

        var result = new Dictionary<string, MatArray>(StringComparer.Ordinal);
        int pos = 128;
        while (pos + 8 <= file.Length)
        {
            int dataType = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(pos, 4));
            int numBytes = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(pos + 4, 4));
            pos += 8;
            if (numBytes < 0 || pos + numBytes > file.Length)
                break;

            ReadOnlySpan<byte> payload = file.AsSpan(pos, numBytes);
            int padded = (numBytes + 7) & ~7;
            pos += padded;

            if (dataType == MiCompressed)
            {
                using var ms = new MemoryStream(payload.ToArray());
                using var z = new ZLibStream(ms, CompressionMode.Decompress);
                using var outMs = new MemoryStream();
                z.CopyTo(outMs);
                byte[] dec = outMs.ToArray();
                if (dec.Length >= 8)
                {
                    int innerType = BinaryPrimitives.ReadInt32LittleEndian(dec.AsSpan(0, 4));
                    int innerLen = BinaryPrimitives.ReadInt32LittleEndian(dec.AsSpan(4, 4));
                    if (innerType == MiMatrix && 8 + innerLen <= dec.Length)
                    {
                        TryParseMatrix(dec.AsSpan(8, innerLen), allowedNames, result);
                    }
                }
            }
            else if (dataType == MiMatrix)
            {
                TryParseMatrix(payload, allowedNames, result);
            }
        }
        return result;
    }

    private static void TryParseMatrix(ReadOnlySpan<byte> data, HashSet<string>? allowedNames, Dictionary<string, MatArray> result)
    {
        int offset = 0;

        // 1. Array flags subelement
        if (!ReadSubElement(data, ref offset, out int _, out ReadOnlySpan<byte> flagsSpan))
            return;
        if (flagsSpan.Length < 8) return;
        uint flags0 = BinaryPrimitives.ReadUInt32LittleEndian(flagsSpan.Slice(0, 4));
        uint arrayClass = flags0 & 0xFFU;
        bool isComplex = (flags0 & 0x0800U) != 0;
        // Numeric classes: 6=double, 7=single, 8..15=int/uint
        if (arrayClass < 6 || arrayClass > 15 || isComplex)
            return;

        // 2. Dimensions array
        if (!ReadSubElement(data, ref offset, out int _, out ReadOnlySpan<byte> dimsSpan))
            return;
        if (dimsSpan.Length < 8) return;
        int rows = BinaryPrimitives.ReadInt32LittleEndian(dimsSpan.Slice(0, 4));
        int cols = BinaryPrimitives.ReadInt32LittleEndian(dimsSpan.Slice(4, 4));

        // 3. Array name
        if (!ReadSubElement(data, ref offset, out int _, out ReadOnlySpan<byte> nameSpan))
            return;
        string name = Encoding.ASCII.GetString(nameSpan).TrimEnd('\0');
        if (allowedNames is not null && !allowedNames.Contains(name))
            return;

        // 4. Real part
        if (!ReadSubElement(data, ref offset, out int realType, out ReadOnlySpan<byte> realSpan))
            return;

        var mat = new double[rows, cols];
        int total = checked(rows * cols);
        // MATLAB stores arrays in column-major order!
        for (int idx = 0; idx < total; idx++)
        {
            double val = ReadScalar(realSpan, realType, idx);
            int r = idx % rows;
            int c = idx / rows;
            mat[r, c] = val;
        }
        result[name] = new MatArray(name, rows, cols, mat);
    }

    private static bool ReadSubElement(ReadOnlySpan<byte> data, ref int offset, out int dataType, out ReadOnlySpan<byte> payload)
    {
        dataType = 0;
        payload = default;
        if (offset + 8 > data.Length) return false;

        uint first = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(offset, 4));
        int smallByteCount = (int)(first >> 16);
        if (smallByteCount != 0)
        {
            // Small Data Element Format (8 bytes total)
            dataType = (int)(first & 0xFFFFU);
            if (smallByteCount > 4 || offset + 4 + smallByteCount > data.Length) return false;
            payload = data.Slice(offset + 4, smallByteCount);
            offset += 8;
            return true;
        }
        else
        {
            dataType = (int)first;
            int numBytes = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(offset + 4, 4));
            offset += 8;
            if (numBytes < 0 || offset + numBytes > data.Length) return false;
            payload = data.Slice(offset, numBytes);
            offset += (numBytes + 7) & ~7;
            return true;
        }
    }

    private static double ReadScalar(ReadOnlySpan<byte> span, int dataType, int idx) => dataType switch
    {
        MiDouble => BinaryPrimitives.ReadDoubleLittleEndian(span.Slice(idx * 8, 8)),
        MiSingle => BinaryPrimitives.ReadSingleLittleEndian(span.Slice(idx * 4, 4)),
        MiInt64 => BinaryPrimitives.ReadInt64LittleEndian(span.Slice(idx * 8, 8)),
        MiUInt64 => BinaryPrimitives.ReadUInt64LittleEndian(span.Slice(idx * 8, 8)),
        MiInt32 => BinaryPrimitives.ReadInt32LittleEndian(span.Slice(idx * 4, 4)),
        MiUInt32 => BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(idx * 4, 4)),
        MiInt16 => BinaryPrimitives.ReadInt16LittleEndian(span.Slice(idx * 2, 2)),
        MiUInt16 => BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(idx * 2, 2)),
        MiInt8 => (sbyte)span[idx],
        MiUInt8 => span[idx],
        _ => throw new NotSupportedException($"Unsupported MAT v5 numeric element type: {dataType}")
    };
}
