using System.Globalization;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.Shell.Localization;

/// <summary>
/// Shell runtime localization service supporting live zh-CN / en switching without
/// recreating the active project, editor drafts, or selection state.
/// Bridges an optional external <see cref="IShellLocalizationBackend"/> (ALPHA-I18N) when wired by B.
/// </summary>
public interface IShellLocalizationService
{
    string CurrentCultureCode { get; }
    IReadOnlyList<string> SupportedCultureCodes { get; }
    event EventHandler<ShellCultureChangedEventArgs>? CultureChanged;

    string GetString(string key);
    string Format(string key, params object?[] args);
    bool TrySetCulture(string cultureCode);
    void ToggleCulture();
    bool ContainsKey(string key, string? cultureCode = null);
    IReadOnlyList<string> FindMissingKeys(string cultureCode);
}

public sealed class ShellLocalizationService : IShellLocalizationService, IDisposable
{
    private readonly IShellLocalizationBackend? _externalBackend;
    private string _currentCultureCode;
    private bool _disposed;

    public ShellLocalizationService(
        IShellLocalizationBackend? externalBackend = null,
        string? initialCultureCode = null)
    {
        _externalBackend = externalBackend;
        _currentCultureCode = ShellStringResources.NormalizeCulture(
            initialCultureCode ?? externalBackend?.CurrentCultureCode ?? ShellStringResources.ZhCn);

        if (_externalBackend is not null)
        {
            _externalBackend.TrySetCulture(_currentCultureCode);
            _externalBackend.CultureChanged += OnExternalCultureChanged;
        }
    }

    public string CurrentCultureCode => _currentCultureCode;

    public IReadOnlyList<string> SupportedCultureCodes =>
        _externalBackend?.SupportedCultureCodes ?? ShellStringResources.SupportedCultures;

    public event EventHandler<ShellCultureChangedEventArgs>? CultureChanged;

    public string GetString(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return string.Empty;
        }

        if (_externalBackend is not null && _externalBackend.TryGetString(key, out string externalValue) && !string.IsNullOrEmpty(externalValue))
        {
            return externalValue;
        }

        if (ShellStringResources.TryGet(_currentCultureCode, key, out string localValue))
        {
            return localValue;
        }

        // Deterministic fallback: en -> zh-CN -> explicit missing-key marker (never silent empty string).
        if (ShellStringResources.TryGet(ShellStringResources.En, key, out string enFallback))
        {
            return enFallback;
        }

        if (ShellStringResources.TryGet(ShellStringResources.ZhCn, key, out string zhFallback))
        {
            return zhFallback;
        }

        return $"[{key}]";
    }

    public string Format(string key, params object?[] args)
    {
        string template = GetString(key);
        if (args is null || args.Length == 0)
        {
            return template;
        }

        return string.Format(CultureInfo.InvariantCulture, template, args);
    }

    public bool TrySetCulture(string cultureCode)
    {
        if (string.IsNullOrWhiteSpace(cultureCode))
        {
            return false;
        }

        string normalized = ShellStringResources.NormalizeCulture(cultureCode);
        if (!string.Equals(cultureCode.Trim(), ShellStringResources.ZhCn, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(cultureCode.Trim(), ShellStringResources.En, StringComparison.OrdinalIgnoreCase) &&
            !cultureCode.Trim().StartsWith("zh", StringComparison.OrdinalIgnoreCase) &&
            !cultureCode.Trim().StartsWith("en", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (string.Equals(_currentCultureCode, normalized, StringComparison.Ordinal))
        {
            return true;
        }

        string previous = _currentCultureCode;
        _currentCultureCode = normalized;
        _externalBackend?.TrySetCulture(normalized);
        CultureChanged?.Invoke(this, new ShellCultureChangedEventArgs(previous, normalized));
        return true;
    }

    public void ToggleCulture()
    {
        string next = string.Equals(_currentCultureCode, ShellStringResources.ZhCn, StringComparison.Ordinal)
            ? ShellStringResources.En
            : ShellStringResources.ZhCn;
        TrySetCulture(next);
    }

    public bool ContainsKey(string key, string? cultureCode = null)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return false;
        }

        string culture = string.IsNullOrWhiteSpace(cultureCode) ? _currentCultureCode : cultureCode;
        return ShellStringResources.TryGet(culture, key, out _);
    }

    public IReadOnlyList<string> FindMissingKeys(string cultureCode)
        => ShellStringResources.FindMissingKeys(cultureCode);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_externalBackend is not null)
        {
            _externalBackend.CultureChanged -= OnExternalCultureChanged;
        }
    }

    private void OnExternalCultureChanged(object? sender, ShellCultureChangedEventArgs e)
    {
        string normalized = ShellStringResources.NormalizeCulture(e.CurrentCultureCode);
        if (!string.Equals(_currentCultureCode, normalized, StringComparison.Ordinal))
        {
            string previous = _currentCultureCode;
            _currentCultureCode = normalized;
            CultureChanged?.Invoke(this, new ShellCultureChangedEventArgs(previous, normalized));
        }
    }
}
