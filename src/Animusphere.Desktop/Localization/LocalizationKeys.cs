using System.Text.RegularExpressions;

namespace Animusphere.Desktop.Localization;

/// <summary>
/// Module key prefixes. A module owns every key under its prefix and registers exactly one catalog.
/// Adding a prefix is a change to this list by the localization owner.
/// </summary>
public static class LocalizationModules
{
    public const string Common = "common";
    public const string Shell = "shell";
    public const string Editor = "editor";
    public const string Reference = "ref";
    public const string Curves = "curves";
    public const string Modes = "modes";
    public const string Project = "project";

    public static IReadOnlyList<string> All { get; } =
        [Common, Shell, Editor, Reference, Curves, Modes, Project];

    public static bool IsKnown(string? module) => module is not null && All.Contains(module, StringComparer.Ordinal);
}

/// <summary>
/// Key grammar: <c>module.group.name</c> (at least three lowercase segments of [a-z][a-z0-9_]*,
/// separated by dots). Stable error codes map to <c>module.error.code</c> keys.
/// </summary>
public static partial class LocalizationKeys
{
    public const int MaxKeyLength = 128;
    public const string ErrorGroup = "error";

    [GeneratedRegex(@"^[a-z][a-z0-9_]*(\.[a-z][a-z0-9_]*){2,}$", RegexOptions.CultureInvariant)]
    private static partial Regex KeyPattern();

    [GeneratedRegex(@"^[A-Z][A-Z0-9_]*$", RegexOptions.CultureInvariant)]
    private static partial Regex ErrorCodePattern();

    public static bool IsValid(string? key) =>
        key is { Length: > 0 and <= MaxKeyLength } && KeyPattern().IsMatch(key);

    public static bool IsValidErrorCode(string? code) =>
        code is { Length: > 0 and <= 96 } && ErrorCodePattern().IsMatch(code);

    public static string ModuleOf(string key)
    {
        if (!IsValid(key))
        {
            throw new ArgumentException($"Invalid localization key '{key}'.", nameof(key));
        }

        return key[..key.IndexOf('.')];
    }

    /// <summary>Maps a stable machine error code (e.g. EDITOR_INVALID_NUMBER) to its message key.</summary>
    public static string ForErrorCode(string module, string code)
    {
        if (!LocalizationModules.IsKnown(module))
        {
            throw new ArgumentException($"Unknown localization module '{module}'.", nameof(module));
        }

        if (!IsValidErrorCode(code))
        {
            throw new ArgumentException($"Invalid error code '{code}'.", nameof(code));
        }

        return $"{module}.{ErrorGroup}.{code.ToLowerInvariant()}";
    }
}
