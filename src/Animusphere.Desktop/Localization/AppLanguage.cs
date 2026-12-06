using System.Globalization;

namespace Animusphere.Desktop.Localization;

/// <summary>
/// Languages the desktop shell can display. Language only affects display text; file fields,
/// enum names, machine exports and hashes stay culture-invariant.
/// </summary>
public enum AppLanguage
{
    ZhCn = 0,
    En = 1
}

public static class AppLanguages
{
    public const string ZhCnTag = "zh-CN";
    public const string EnTag = "en";

    public static AppLanguage Default => AppLanguage.ZhCn;

    public static IReadOnlyList<AppLanguage> All { get; } = [AppLanguage.ZhCn, AppLanguage.En];

    public static string ToTag(this AppLanguage language) => language switch
    {
        AppLanguage.ZhCn => ZhCnTag,
        AppLanguage.En => EnTag,
        _ => throw new ArgumentOutOfRangeException(nameof(language), language, "Unsupported language.")
    };

    /// <summary>Culture for display-only use. Never assign it to the thread or process default culture.</summary>
    public static CultureInfo ToCulture(this AppLanguage language) => CultureInfo.GetCultureInfo(language.ToTag());

    /// <summary>The other supported language, used as the single fallback.</summary>
    public static AppLanguage FallbackOf(this AppLanguage language) => language switch
    {
        AppLanguage.ZhCn => AppLanguage.En,
        AppLanguage.En => AppLanguage.ZhCn,
        _ => throw new ArgumentOutOfRangeException(nameof(language), language, "Unsupported language.")
    };

    /// <summary>Parses a BCP-47-like tag (zh, zh-CN, zh_cn, zh-Hans-CN, en, en-US ...). Returns false when unsupported.</summary>
    public static bool TryParse(string? tag, out AppLanguage language)
    {
        language = default;
        if (string.IsNullOrWhiteSpace(tag))
        {
            return false;
        }

        string[] parts = tag.Trim().Replace('_', '-').ToLowerInvariant().Split('-');
        switch (parts[0])
        {
            case "zh" when parts.Length == 1 || Array.Exists(parts, p => p is "cn" or "hans"):
                language = AppLanguage.ZhCn;
                return true;
            case "en":
                language = AppLanguage.En;
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// Picks the startup language: a valid saved preference wins, then the system UI language,
    /// then <see cref="Default"/>. Persisting the preference is the Shell's responsibility.
    /// </summary>
    public static AppLanguage Resolve(string? savedPreference, string? systemUiTag)
    {
        if (TryParse(savedPreference, out AppLanguage saved))
        {
            return saved;
        }

        return TryParse(systemUiTag, out AppLanguage system) ? system : Default;
    }
}
