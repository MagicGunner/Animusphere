using System.ComponentModel;

namespace Animusphere.Desktop.Localization;

/// <summary>
/// A text value bound to a key (and optional format arguments) that refreshes itself when the
/// language changes or catalogs are registered, so views update in place without being rebuilt.
/// Dispose it to unsubscribe from the service.
/// </summary>
public sealed class LocalizedText : INotifyPropertyChanged, IDisposable
{
    private readonly ILocalizationService _service;
    private object?[] _arguments;
    private string _text;
    private bool _disposed;

    public LocalizedText(ILocalizationService service, string key, params object?[] arguments)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        _service = service;
        Key = key;
        _arguments = arguments ?? [];
        _text = Resolve();
        _service.LanguageChanged += OnServiceChanged;
        _service.CatalogsChanged += OnServiceChanged;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Key { get; }

    public string Text => _text;

    public void SetArguments(params object?[] arguments)
    {
        _arguments = arguments ?? [];
        Refresh();
    }

    public override string ToString() => _text;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _service.LanguageChanged -= OnServiceChanged;
        _service.CatalogsChanged -= OnServiceChanged;
    }

    private void OnServiceChanged(object? sender, EventArgs e) => Refresh();

    private void Refresh()
    {
        string updated = Resolve();
        if (string.Equals(updated, _text, StringComparison.Ordinal))
        {
            return;
        }

        _text = updated;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Text)));
    }

    private string Resolve() => _arguments.Length == 0 ? _service.Get(Key) : _service.Format(Key, _arguments);
}

/// <summary>
/// Indexer-style binding source (<c>Strings[key]</c>) that raises <c>Item[]</c> on every language
/// or catalog change, for XAML bindings that cannot hold one <see cref="LocalizedText"/> per label.
/// </summary>
public sealed class LocalizationBindingSource : INotifyPropertyChanged
{
    private const string IndexerPropertyName = "Item[]";

    private readonly ILocalizationService _service;

    public LocalizationBindingSource(ILocalizationService service)
    {
        ArgumentNullException.ThrowIfNull(service);
        _service = service;
        _service.LanguageChanged += (_, _) => RaiseIndexerChanged();
        _service.CatalogsChanged += (_, _) => RaiseIndexerChanged();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string this[string key] => _service.Get(key);

    private void RaiseIndexerChanged() =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(IndexerPropertyName));
}
