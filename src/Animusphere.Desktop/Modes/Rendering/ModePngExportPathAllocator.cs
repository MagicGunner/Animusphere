using System.Globalization;

namespace Animusphere.Desktop.Modes.Rendering;

/// <summary>
/// Allocates collision-free PNG export paths so consecutive or concurrent exports within the same second
/// never overwrite previous files. Uses atomic <see cref="FileMode.CreateNew"/> reservation and
/// temporary-file atomic replacement on commit.
/// </summary>
public static class ModePngExportPathAllocator
{
    private const int MaxSameSecondAttempts = 10_000;
    private static readonly byte[] PngSignature = [137, 80, 78, 71, 13, 10, 26, 10];

    public static string ReserveUniquePngPath(
        string directory,
        string filePrefix,
        DateTimeOffset? timestampLocal = null)
    {
        if (string.IsNullOrWhiteSpace(directory))
        {
            throw new ArgumentException("Export directory must be non-empty.", nameof(directory));
        }

        if (string.IsNullOrWhiteSpace(filePrefix))
        {
            throw new ArgumentException("File prefix must be non-empty.", nameof(filePrefix));
        }

        string fullDir = Path.GetFullPath(directory);
        Directory.CreateDirectory(fullDir);

        string safePrefix = SanitizePrefix(filePrefix);
        string stamp = (timestampLocal ?? DateTimeOffset.Now).ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);

        for (int seq = 0; seq < MaxSameSecondAttempts; seq++)
        {
            string fileName = seq == 0
                ? $"{safePrefix}-{stamp}.png"
                : string.Create(CultureInfo.InvariantCulture, $"{safePrefix}-{stamp}-{seq:D2}.png");
            string candidate = Path.Combine(fullDir, fileName);

            try
            {
                using var reservation = new FileStream(candidate, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                return candidate;
            }
            catch (IOException) when (File.Exists(candidate))
            {
                // Same-second collision: advance sequence suffix cleanly without overwriting existing file.
            }
        }

        throw new IOException($"Unable to allocate a unique PNG filename in '{fullDir}' for timestamp '{stamp}' after {MaxSameSecondAttempts} attempts.");
    }

    public static void CommitPngToReservedPath(string reservedPath, Action<string> writePngToTempPath)
    {
        if (string.IsNullOrWhiteSpace(reservedPath))
        {
            throw new ArgumentException("Reserved path must be non-empty.", nameof(reservedPath));
        }

        ArgumentNullException.ThrowIfNull(writePngToTempPath);

        string fullPath = Path.GetFullPath(reservedPath);
        string dir = Path.GetDirectoryName(fullPath)
            ?? throw new InvalidOperationException("Cannot determine parent directory for export path.");
        Directory.CreateDirectory(dir);

        string tempPath = Path.Combine(dir, $".{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            writePngToTempPath(tempPath);

            ValidatePngFile(tempPath);
            File.Move(tempPath, fullPath, overwrite: true);
        }
        catch
        {
            TryDeleteQuietly(tempPath);
            TryDeleteQuietly(fullPath);
            throw;
        }
    }

    private static void ValidatePngFile(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists || info.Length < PngSignature.Length)
        {
            throw new InvalidDataException($"Exported PNG file '{path}' is missing or empty.");
        }

        Span<byte> header = stackalloc byte[8];
        using var fs = File.OpenRead(path);
        int read = fs.Read(header);
        if (read != PngSignature.Length || !header.SequenceEqual(PngSignature))
        {
            throw new InvalidDataException($"Exported file '{path}' does not have a valid PNG signature.");
        }
    }

    private static string SanitizePrefix(string prefix)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        var chars = new char[prefix.Length];
        int len = 0;
        foreach (char c in prefix.Trim())
        {
            chars[len++] = Array.IndexOf(invalid, c) >= 0 || char.IsWhiteSpace(c) ? '-' : c;
        }

        string cleaned = new string(chars, 0, len).Trim('-');
        return string.IsNullOrWhiteSpace(cleaned) ? "animusphere-mode3d" : cleaned;
    }

    private static void TryDeleteQuietly(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Best-effort cleanup of failed export artifacts.
        }
    }
}
