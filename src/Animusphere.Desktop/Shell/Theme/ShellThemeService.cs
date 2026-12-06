using Avalonia;
using Avalonia.Styling;
using Animusphere.Desktop.Shell.Settings;

namespace Animusphere.Desktop.Shell.Theme;

public sealed class ShellThemeChangedEventArgs : EventArgs
{
    public ShellThemeChangedEventArgs(ShellThemePreference previousTheme, ShellThemePreference currentTheme)
    {
        PreviousTheme = previousTheme;
        CurrentTheme = currentTheme;
    }

    public ShellThemePreference PreviousTheme { get; }
    public ShellThemePreference CurrentTheme { get; }
}

/// <summary>
/// Manages Avalonia theme variant switching (Light / Dark / System) without
/// reconstructing workspace state or obscuring safety lock, provenance, or classification notices.
/// </summary>
public interface IShellThemeService
{
    ShellThemePreference CurrentTheme { get; }
    ThemeVariant ResolvedThemeVariant { get; }
    event EventHandler<ShellThemeChangedEventArgs>? ThemeChanged;

    void SetTheme(ShellThemePreference theme);
}

public sealed class ShellThemeService : IShellThemeService
{
    private ShellThemePreference _currentTheme;

    public ShellThemeService(ShellThemePreference initialTheme = ShellThemePreference.System)
    {
        _currentTheme = Enum.IsDefined(initialTheme) ? initialTheme : ShellThemePreference.System;
        ApplyToApplication(_currentTheme);
    }

    public ShellThemePreference CurrentTheme => _currentTheme;

    public ThemeVariant ResolvedThemeVariant => MapThemeVariant(_currentTheme);

    public event EventHandler<ShellThemeChangedEventArgs>? ThemeChanged;

    public void SetTheme(ShellThemePreference theme)
    {
        if (!Enum.IsDefined(theme))
        {
            return;
        }

        if (_currentTheme == theme)
        {
            ApplyToApplication(theme);
            return;
        }

        ShellThemePreference previous = _currentTheme;
        _currentTheme = theme;
        ApplyToApplication(theme);
        ThemeChanged?.Invoke(this, new ShellThemeChangedEventArgs(previous, theme));
    }

    public static ThemeVariant MapThemeVariant(ShellThemePreference preference) => preference switch
    {
        ShellThemePreference.Light => ThemeVariant.Light,
        ShellThemePreference.Dark => ThemeVariant.Dark,
        _ => ThemeVariant.Default
    };

    private static void ApplyToApplication(ShellThemePreference preference)
    {
        if (Application.Current is { } app)
        {
            app.RequestedThemeVariant = MapThemeVariant(preference);
        }
    }
}
