namespace Animusphere.Desktop.Storage;

/// <summary>Host-supplied settings for the project storage services. Nothing here touches the UI stack.</summary>
public sealed record ProjectStorageOptions
{
    /// <summary>Directory holding the recent-projects list. Required; the host chooses a per-user location.</summary>
    public required string RecentFilesDirectory { get; init; }

    public string AnalysisLogDirectory => Path.Combine(RecentFilesDirectory, "log");

    public int MaxRecentCount { get; init; } = 10;

    public ProjectPackageLimits Limits { get; init; } = new();

    public string CreatedByVersion { get; init; } = $"Animusphere/{typeof(ProjectStorageOptions).Assembly.GetName().Version?.ToString(3)}";

    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    public const string RecentFileName = "recent-projects.json";

    public static string GetDefaultRecentFilesDirectory()
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localAppData))
        {
            localAppData = AppContext.BaseDirectory;
        }

        return Path.Combine(localAppData, "Animusphere");
    }

    public static ProjectStorageOptions CreateDefault() => new()
    {
        RecentFilesDirectory = GetDefaultRecentFilesDirectory()
    };
}
