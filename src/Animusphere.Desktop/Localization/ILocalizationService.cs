using System.Globalization;

namespace Animusphere.Desktop.Localization;

public enum LookupSource
{
    /// <summary>Found in the current language.</summary>
    Exact = 0,

    /// <summary>Missing in the current language, found in the other language.</summary>
    Fallback = 1,

    /// <summary>Missing in both languages; a visible marker is returned.</summary>
    Missing = 2
}

public readonly record struct LocalizedLookup(string Text, LookupSource Source, AppLanguage? LanguageUsed);

public sealed class LanguageChangedEventArgs : EventArgs
{
    public LanguageChangedEventArgs(AppLanguage previous, AppLanguage current, long revision)
    {
        Previous = previous;
        Current = current;
        Revision = revision;
    }

    public AppLanguage Previous { get; }

    public AppLanguage Current { get; }

    /// <summary>Monotonic counter; asynchronous consumers can discard work started under an older revision.</summary>
    public long Revision { get; }
}

public sealed class LocalizationOptions
{
    public AppLanguage InitialLanguage { get; set; } = AppLanguages.Default;

    /// <summary>When true a missing key throws instead of returning a marker. Intended for tests and CI.</summary>
    public bool ThrowOnMissingKey { get; set; }
}

public interface ILocalizationService
{
    AppLanguage CurrentLanguage { get; }

    /// <summary>Display-only culture of <see cref="CurrentLanguage"/>. Not applied to parsing, hashing or export.</summary>
    CultureInfo Culture { get; }

    long Revision { get; }

    /// <summary>Raised after the language changed, on the thread that called <see cref="SetLanguage"/>.</summary>
    event EventHandler<LanguageChangedEventArgs>? LanguageChanged;

    /// <summary>Raised after a catalog was registered.</summary>
    event EventHandler? CatalogsChanged;

    /// <summary>Switches language in place. Returns false when the language is already current.</summary>
    bool SetLanguage(AppLanguage language);

    void RegisterCatalog(LocalizationCatalog catalog);

    /// <summary>Raw template text for a key; missing keys yield a visible marker (or throw in strict mode).</summary>
    string Get(string key);

    /// <summary>Template formatted with invariant number/date formatting so numeric text is region independent.</summary>
    string Format(string key, params object?[] args);

    LocalizedLookup Lookup(string key);

    /// <summary>Keys that were requested but found nowhere since startup.</summary>
    IReadOnlyCollection<string> ObservedMissingKeys { get; }

    /// <summary>Keys that were served from the other language since startup.</summary>
    IReadOnlyCollection<string> ObservedFallbackKeys { get; }

    LocalizationAudit Audit();
}
