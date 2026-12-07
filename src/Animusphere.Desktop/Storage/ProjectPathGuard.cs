namespace Animusphere.Desktop.Storage;

/// <summary>
/// Validates user-supplied project file paths. Rejected: relative or rooted-only paths, <c>..</c> segments,
/// NUL/control/invalid characters, device (<c>\\?\</c>, <c>\\.\</c>) and UNC paths, alternate data streams,
/// reserved Windows device names, trailing dots/spaces and a wrong extension. UNC shares are refused on purpose
/// (remote atomic replacement semantics are not guaranteed); this is a documented Alpha 2 limitation.
/// </summary>
internal static class ProjectPathGuard
{
    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
        "COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    /// <returns>The normalized full path, or <c>null</c> with a stable code and reason.</returns>
    public static string? TryNormalize(
        string? path,
        int maxChars,
        bool requireExtension,
        out string? code,
        out string? reason)
    {
        code = null;
        reason = null;

        if (string.IsNullOrWhiteSpace(path))
        {
            return Fail(StorageDiagnosticCodes.PathInvalid, "The path is empty.", out code, out reason);
        }

        if (path.Length > maxChars)
        {
            return Fail(StorageDiagnosticCodes.PathInvalid, $"The path exceeds {maxChars} characters.", out code, out reason);
        }

        foreach (char c in path)
        {
            if (c < 0x20 || c == '"' || c == '<' || c == '>' || c == '|' || c == '*' || c == '?')
            {
                return Fail(StorageDiagnosticCodes.PathInvalid, "The path contains an invalid character.", out code, out reason);
            }
        }

        if (path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal))
        {
            return Fail(StorageDiagnosticCodes.PathInvalid, "Device and network (UNC) paths are not supported.", out code, out reason);
        }

        if (!Path.IsPathFullyQualified(path))
        {
            return Fail(StorageDiagnosticCodes.PathInvalid, "The path must be fully qualified.", out code, out reason);
        }

        string root = Path.GetPathRoot(path) ?? string.Empty;
        string remainder = path[root.Length..];
        if (remainder.Contains(':'))
        {
            return Fail(StorageDiagnosticCodes.PathInvalid, "Alternate data streams are not allowed.", out code, out reason);
        }

        foreach (string segment in remainder.Split('\\', '/'))
        {
            if (segment.Length == 0)
            {
                continue;
            }

            if (segment is "." or "..")
            {
                return Fail(StorageDiagnosticCodes.PathInvalid, "Relative path segments ('.' or '..') are not allowed.", out code, out reason);
            }

            if (segment.EndsWith('.') || segment.EndsWith(' '))
            {
                return Fail(StorageDiagnosticCodes.PathInvalid, "Path segments must not end with a dot or space.", out code, out reason);
            }

            string stem = segment;
            int dot = stem.IndexOf('.');
            if (dot >= 0)
            {
                stem = stem[..dot];
            }

            if (ReservedNames.Contains(stem.TrimEnd()))
            {
                return Fail(StorageDiagnosticCodes.PathInvalid, $"'{segment}' is a reserved device name.", out code, out reason);
            }
        }

        string full;
        try
        {
            full = Path.GetFullPath(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return Fail(StorageDiagnosticCodes.PathInvalid, ex.Message, out code, out reason);
        }

        if (requireExtension)
        {
            if (!ProjectPackageFormat.HasProjectExtension(full))
            {
                return Fail(
                    StorageDiagnosticCodes.PathExtensionInvalid,
                    $"A project file must use the '{ProjectPackageFormat.FileExtension}' extension.",
                    out code,
                    out reason);
            }

            if (string.IsNullOrWhiteSpace(Path.GetFileNameWithoutExtension(full)))
            {
                return Fail(
                    StorageDiagnosticCodes.PathInvalid,
                    "A project file must have a non-empty file name before the extension.",
                    out code,
                    out reason);
            }
        }

        return full;
    }

    public static StringComparer PathComparer =>
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private static string? Fail(string failCode, string failReason, out string? code, out string? reason)
    {
        code = failCode;
        reason = failReason;
        return null;
    }
}
