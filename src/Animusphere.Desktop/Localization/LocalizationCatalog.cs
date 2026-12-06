namespace Animusphere.Desktop.Localization;

/// <summary>
/// Immutable bilingual resources owned by one module. Keys must start with the module prefix.
/// Completeness between languages is reported by the audit, not enforced here, so that a missing
/// key stays observable instead of making the module unloadable.
/// </summary>
public sealed class LocalizationCatalog
{
    private readonly IReadOnlyDictionary<string, string> _zhCn;
    private readonly IReadOnlyDictionary<string, string> _en;

    public LocalizationCatalog(
        string module,
        IReadOnlyDictionary<string, string> zhCn,
        IReadOnlyDictionary<string, string> en)
    {
        ArgumentNullException.ThrowIfNull(zhCn);
        ArgumentNullException.ThrowIfNull(en);
        if (!LocalizationModules.IsKnown(module))
        {
            throw new ArgumentException($"Unknown localization module '{module}'.", nameof(module));
        }

        Module = module;
        _zhCn = Validate(module, zhCn, nameof(zhCn));
        _en = Validate(module, en, nameof(en));
    }

    public string Module { get; }

    public IReadOnlyDictionary<string, string> Entries(AppLanguage language) => language switch
    {
        AppLanguage.ZhCn => _zhCn,
        AppLanguage.En => _en,
        _ => throw new ArgumentOutOfRangeException(nameof(language), language, "Unsupported language.")
    };

    public IEnumerable<string> AllKeys => _zhCn.Keys.Union(_en.Keys, StringComparer.Ordinal);

    /// <summary>Builds a catalog from (key, zh-CN, en) rows; a duplicate key is rejected.</summary>
    public static LocalizationCatalog FromEntries(string module, params (string Key, string ZhCn, string En)[] rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var zhCn = new Dictionary<string, string>(StringComparer.Ordinal);
        var en = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach ((string key, string zh, string english) in rows)
        {
            if (!zhCn.TryAdd(key, zh))
            {
                throw new ArgumentException($"Duplicate localization key '{key}'.", nameof(rows));
            }

            en.Add(key, english);
        }

        return new LocalizationCatalog(module, zhCn, en);
    }

    private static IReadOnlyDictionary<string, string> Validate(
        string module,
        IReadOnlyDictionary<string, string> source,
        string parameterName)
    {
        var copy = new Dictionary<string, string>(source.Count, StringComparer.Ordinal);
        foreach ((string key, string value) in source)
        {
            if (!LocalizationKeys.IsValid(key))
            {
                throw new ArgumentException($"Invalid localization key '{key}'.", parameterName);
            }

            if (!key.StartsWith(module + ".", StringComparison.Ordinal))
            {
                throw new ArgumentException($"Key '{key}' is outside module prefix '{module}'.", parameterName);
            }

            ArgumentNullException.ThrowIfNull(value, key);
            copy.Add(key, value);
        }

        return copy.AsReadOnly();
    }
}
