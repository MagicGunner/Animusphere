using Animusphere.Desktop.Localization;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.Bootstrap;

internal sealed class ShellLanguageBridge : IShellLocalizationBackend
{
    private readonly ILocalizationService service;

    public ShellLanguageBridge(ILocalizationService service)
    {
        this.service = service;
        service.LanguageChanged += (_, e) => CultureChanged?.Invoke(this,
            new ShellCultureChangedEventArgs(e.Previous.ToTag(), e.Current.ToTag()));
    }

    internal static string Key(string key) => "shell.ui." + key.ToLowerInvariant();

    public string CurrentCultureCode => service.CurrentLanguage.ToTag();
    public IReadOnlyList<string> SupportedCultureCodes { get; } = ["zh-CN", "en"];
    public event EventHandler<ShellCultureChangedEventArgs>? CultureChanged;

    public bool TrySetCulture(string cultureCode)
    {
        if (!SupportedCultureCodes.Contains(cultureCode)) return false;
        service.SetLanguage(AppLanguages.Resolve(cultureCode, null));
        return true;
    }

    public bool TryGetString(string key, out string value)
    {
        value = service.Get(Key(key));
        return !string.IsNullOrEmpty(value);
    }
}
