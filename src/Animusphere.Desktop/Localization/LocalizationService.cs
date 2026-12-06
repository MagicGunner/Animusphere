using System.Globalization;

namespace Animusphere.Desktop.Localization;

/// <summary>
/// In-process language service. The language switches in place and notifies subscribers; it never
/// changes <see cref="CultureInfo.CurrentCulture"/>, so number parsing, drafts, exports and hashes
/// are unaffected by the display language.
/// </summary>
public sealed class LocalizationService : ILocalizationService
{
    private readonly object _gate = new();
    private readonly Dictionary<string, LocalizationCatalog> _catalogs = new(StringComparer.Ordinal);
    private readonly HashSet<string> _missing = new(StringComparer.Ordinal);
    private readonly HashSet<string> _fallback = new(StringComparer.Ordinal);
    private readonly bool _throwOnMissingKey;
    private AppLanguage _language;
    private long _revision;

    public LocalizationService(IEnumerable<LocalizationCatalog> catalogs, LocalizationOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(catalogs);
        options ??= new LocalizationOptions();
        if (!Enum.IsDefined(options.InitialLanguage))
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.InitialLanguage, "Unsupported initial language.");
        }

        _language = options.InitialLanguage;
        _throwOnMissingKey = options.ThrowOnMissingKey;
        foreach (LocalizationCatalog catalog in catalogs)
        {
            AddCatalog(catalog);
        }
    }

    public event EventHandler<LanguageChangedEventArgs>? LanguageChanged;

    public event EventHandler? CatalogsChanged;

    public AppLanguage CurrentLanguage
    {
        get
        {
            lock (_gate)
            {
                return _language;
            }
        }
    }

    public CultureInfo Culture => CurrentLanguage.ToCulture();

    public long Revision
    {
        get
        {
            lock (_gate)
            {
                return _revision;
            }
        }
    }

    public IReadOnlyCollection<string> ObservedMissingKeys
    {
        get
        {
            lock (_gate)
            {
                return [.. _missing.Order(StringComparer.Ordinal)];
            }
        }
    }

    public IReadOnlyCollection<string> ObservedFallbackKeys
    {
        get
        {
            lock (_gate)
            {
                return [.. _fallback.Order(StringComparer.Ordinal)];
            }
        }
    }

    public bool SetLanguage(AppLanguage language)
    {
        if (!Enum.IsDefined(language))
        {
            throw new ArgumentOutOfRangeException(nameof(language), language, "Unsupported language.");
        }

        LanguageChangedEventArgs args;
        lock (_gate)
        {
            if (_language == language)
            {
                return false;
            }

            AppLanguage previous = _language;
            _language = language;
            _revision++;
            args = new LanguageChangedEventArgs(previous, language, _revision);
        }

        Raise(LanguageChanged, handler => handler(this, args));
        return true;
    }

    public void RegisterCatalog(LocalizationCatalog catalog)
    {
        lock (_gate)
        {
            AddCatalog(catalog);
            _revision++;
        }

        Raise(CatalogsChanged, handler => handler(this, EventArgs.Empty));
    }

    public string Get(string key) => Lookup(key).Text;

    public string Format(string key, params object?[] args)
    {
        LocalizedLookup lookup = Lookup(key);
        if (lookup.Source == LookupSource.Missing)
        {
            return lookup.Text;
        }

        try
        {
            return string.Format(CultureInfo.InvariantCulture, lookup.Text, args);
        }
        catch (FormatException)
        {
            // A broken template must not crash the UI; the audit reports malformed templates.
            return lookup.Text;
        }
    }

    public LocalizedLookup Lookup(string key)
    {
        lock (_gate)
        {
            if (TryFind(key, _language, out string? text))
            {
                return new LocalizedLookup(text, LookupSource.Exact, _language);
            }

            AppLanguage other = _language.FallbackOf();
            if (TryFind(key, other, out text))
            {
                _fallback.Add(key);
                return new LocalizedLookup(text, LookupSource.Fallback, other);
            }

            _missing.Add(key ?? string.Empty);
        }

        if (_throwOnMissingKey)
        {
            throw new KeyNotFoundException($"Localization key '{key}' is missing in all languages.");
        }

        return new LocalizedLookup($"[!{key}]", LookupSource.Missing, null);
    }

    public LocalizationAudit Audit()
    {
        lock (_gate)
        {
            return LocalizationAudit.Run([.. _catalogs.Values]);
        }
    }

    private bool TryFind(string key, AppLanguage language, out string text)
    {
        text = string.Empty;
        if (!LocalizationKeys.IsValid(key))
        {
            return false;
        }

        string module = key[..key.IndexOf('.')];
        return _catalogs.TryGetValue(module, out LocalizationCatalog? catalog) &&
               catalog.Entries(language).TryGetValue(key, out text!);
    }

    private void AddCatalog(LocalizationCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        if (!_catalogs.TryAdd(catalog.Module, catalog))
        {
            throw new InvalidOperationException($"A catalog for module '{catalog.Module}' is already registered.");
        }
    }

    /// <summary>Calls every subscriber even if one throws, then reports all failures together.</summary>
    private static void Raise<THandler>(THandler? handlers, Action<THandler> invoke)
        where THandler : Delegate
    {
        if (handlers is null)
        {
            return;
        }

        List<Exception>? failures = null;
        foreach (Delegate subscriber in handlers.GetInvocationList())
        {
            try
            {
                invoke((THandler)subscriber);
            }
            catch (Exception ex)
            {
                (failures ??= []).Add(ex);
            }
        }

        if (failures is not null)
        {
            throw new AggregateException("One or more localization subscribers failed.", failures);
        }
    }
}
