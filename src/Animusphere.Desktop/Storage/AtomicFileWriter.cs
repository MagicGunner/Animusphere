using System.Security.Cryptography;

namespace Animusphere.Desktop.Storage;

/// <summary>
/// Crash-safe replacement: write a sibling temp file, flush to disk, re-read and compare it, then swap it in.
/// A failure at any step leaves the existing target untouched and removes the temp file.
/// </summary>
internal static class AtomicFileWriter
{
    public static void Write(string targetPath, byte[] bytes, bool overwrite, CancellationToken cancellationToken)
    {
        string directory = Path.GetDirectoryName(targetPath)
            ?? throw new StoragePackageException(StorageDiagnosticCodes.PathInvalid, "The target has no directory.");
        string temp = Path.Combine(directory, $".{Path.GetFileName(targetPath)}.tmp-{Guid.NewGuid():N}");

        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.WriteThrough))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(flushToDisk: true);
            }

            byte[] readBack = File.ReadAllBytes(temp);
            if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(readBack), SHA256.HashData(bytes)))
            {
                throw new StoragePackageException(
                    StorageDiagnosticCodes.VerifyFailed,
                    "The temporary file did not read back identically; the original file was not modified.");
            }

            cancellationToken.ThrowIfCancellationRequested();

            if (File.Exists(targetPath))
            {
                if (!overwrite)
                {
                    throw new StoragePackageException(
                        StorageDiagnosticCodes.OverwriteNotConfirmed,
                        "The target file exists and overwriting was not confirmed.");
                }

                File.Replace(temp, targetPath, destinationBackupFileName: null);
            }
            else
            {
                File.Move(temp, targetPath, overwrite: false);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new StoragePackageException(
                StorageDiagnosticCodes.WriteFailed,
                $"The file could not be written ({ex.GetType().Name}); the original file was not modified.",
                ex);
        }
        finally
        {
            TryDelete(temp);
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort: a leftover dot-prefixed temp file is harmless and never read as a project.
        }
    }
}
