using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Animusphere.Desktop.Shell.Settings;

public enum ToolbarDisplayMode
{
    IconOnly = 0,
    IconAndText = 1
}

public enum ToolbarIconSize
{
    Compact = 0,
    Standard = 1
}

public enum ToolbarGroupId
{
    File = 0,
    Edit = 1,
    Section = 2,
    View = 3,
    Analysis = 4,
    Result = 5
}

public sealed record ToolbarEntryConfig(
    string CommandId,
    bool IsSeparator = false,
    bool IsVisible = true)
{
    public static ToolbarEntryConfig Separator() => new("__separator__", IsSeparator: true, IsVisible: true);
}

public sealed record ToolbarConfiguration(
    int SchemaVersion,
    ToolbarDisplayMode DisplayMode,
    ToolbarIconSize IconSize,
    Dictionary<ToolbarGroupId, bool> GroupVisibility,
    List<ToolbarEntryConfig> Entries)
{
    public const int CurrentSchemaVersion = 1;

    public static ToolbarConfiguration CreateDefault() => new(
        SchemaVersion: CurrentSchemaVersion,
        DisplayMode: ToolbarDisplayMode.IconOnly,
        IconSize: ToolbarIconSize.Standard,
        GroupVisibility: new Dictionary<ToolbarGroupId, bool>
        {
            [ToolbarGroupId.File] = true,
            [ToolbarGroupId.Edit] = true,
            [ToolbarGroupId.Section] = true,
            [ToolbarGroupId.View] = true,
            [ToolbarGroupId.Analysis] = true,
            [ToolbarGroupId.Result] = true
        },
        Entries:
        [
            new("file.new"),
            new("file.open"),
            new("file.save"),
            new("file.saveAs", IsVisible: false),
            ToolbarEntryConfig.Separator(),
            new("edit.undo"),
            new("edit.redo"),
            new("edit.copyToCustom"),
            new("edit.delete", IsVisible: false),
            ToolbarEntryConfig.Separator(),
            new("section.open"),
            new("section.closed"),
            new("section.custom"),
            new("section.meshEdit", IsVisible: false),
            new("section.meshRestore", IsVisible: false),
            ToolbarEntryConfig.Separator(),
            new("view.zoomIn"),
            new("view.zoomOut"),
            new("view.fit"),
            new("view.grid", IsVisible: false),
            new("view.nodes", IsVisible: false),
            new("view.strips", IsVisible: false),
            new("view.dims", IsVisible: false),
            new("view.stress", IsVisible: false),
            ToolbarEntryConfig.Separator(),
            new("analysis.run", IsVisible: false),
            new("analysis.cancel", IsVisible: false),
            new("analysis.batch"),
            new("analysis.details"),
            ToolbarEntryConfig.Separator(),
            new("result.curves"),
            new("result.mode3d"),
            new("result.exportCsv"),
            new("result.exportPng")
        ]);
}

public sealed record WorkspaceLayoutSettings(
    int SchemaVersion,
    bool ShowToolbar,
    bool ShowStatusBar,
    bool IsEditorLeftPanelVisible,
    bool IsEditorRightPanelVisible,
    double EditorLeftPanelWidth,
    double EditorRightPanelWidth,
    bool IsCurvesRightPanelVisible,
    double CurvesRightPanelWidth,
    bool IsMode3DRightPanelVisible,
    double Mode3DRightPanelWidth)
{
    public const int CurrentSchemaVersion = 1;

    public static WorkspaceLayoutSettings Default { get; } = new(
        SchemaVersion: CurrentSchemaVersion,
        ShowToolbar: true,
        ShowStatusBar: true,
        IsEditorLeftPanelVisible: true,
        IsEditorRightPanelVisible: true,
        EditorLeftPanelWidth: 340,
        EditorRightPanelWidth: 300,
        IsCurvesRightPanelVisible: true,
        CurvesRightPanelWidth: 300,
        IsMode3DRightPanelVisible: true,
        Mode3DRightPanelWidth: 272);
}

public sealed record UiPreferencesSnapshot(
    ToolbarConfiguration Toolbar,
    WorkspaceLayoutSettings Layout);

/// <summary>
/// Persists user toolbar customization and workspace panel layout atomically in the user's
/// local application data directory, completely independent of project files and solver boundaries.
/// </summary>
public interface IUiPreferencesStore
{
    string FilePath { get; }
    string? LastSaveError { get; }
    UiPreferencesSnapshot Load();
    bool Save(UiPreferencesSnapshot snapshot);
}

public sealed class JsonUiPreferencesStore : IUiPreferencesStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public JsonUiPreferencesStore(string? filePath = null)
    {
        FilePath = string.IsNullOrWhiteSpace(filePath)
            ? GetDefaultPath()
            : Path.GetFullPath(filePath);
    }

    public string FilePath { get; }
    public string? LastSaveError { get; private set; }

    public static string GetDefaultPath()
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localAppData))
        {
            localAppData = AppContext.BaseDirectory;
        }

        return Path.Combine(localAppData, "Animusphere", "ui-preferences.json");
    }

    public UiPreferencesSnapshot Load()
    {
        if (!File.Exists(FilePath))
        {
            return new UiPreferencesSnapshot(ToolbarConfiguration.CreateDefault(), WorkspaceLayoutSettings.Default);
        }

        try
        {
            string json = File.ReadAllText(FilePath, Encoding.UTF8);
            UiPreferencesSnapshot? loaded = JsonSerializer.Deserialize<UiPreferencesSnapshot>(json, JsonOptions);
            if (loaded is null)
            {
                return new UiPreferencesSnapshot(ToolbarConfiguration.CreateDefault(), WorkspaceLayoutSettings.Default);
            }

            ToolbarConfiguration toolbar = NormalizeToolbar(loaded.Toolbar);
            WorkspaceLayoutSettings layout = NormalizeLayout(loaded.Layout);
            return new UiPreferencesSnapshot(toolbar, layout);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new UiPreferencesSnapshot(ToolbarConfiguration.CreateDefault(), WorkspaceLayoutSettings.Default);
        }
    }

    public bool Save(UiPreferencesSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        string? dir = Path.GetDirectoryName(FilePath);
        string tempPath = $"{FilePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string json = JsonSerializer.Serialize(snapshot, JsonOptions);
            File.WriteAllText(tempPath, json, new UTF8Encoding(false));
            File.Move(tempPath, FilePath, overwrite: true);
            LastSaveError = null;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            LastSaveError = ex.Message;
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
            return false;
        }
    }

    private static ToolbarConfiguration NormalizeToolbar(ToolbarConfiguration? config)
    {
        ToolbarConfiguration def = ToolbarConfiguration.CreateDefault();
        if (config is null || config.Entries is null || config.Entries.Count == 0)
        {
            return def;
        }

        var groups = new Dictionary<ToolbarGroupId, bool>(def.GroupVisibility);
        if (config.GroupVisibility is not null)
        {
            foreach (var kv in config.GroupVisibility)
            {
                if (Enum.IsDefined(kv.Key))
                {
                    groups[kv.Key] = kv.Value;
                }
            }
        }

        ToolbarDisplayMode displayMode = Enum.IsDefined(config.DisplayMode) ? config.DisplayMode : ToolbarDisplayMode.IconOnly;
        ToolbarIconSize iconSize = Enum.IsDefined(config.IconSize) ? config.IconSize : ToolbarIconSize.Standard;
        return new ToolbarConfiguration(ToolbarConfiguration.CurrentSchemaVersion, displayMode, iconSize, groups, config.Entries);
    }

    private static WorkspaceLayoutSettings NormalizeLayout(WorkspaceLayoutSettings? layout)
    {
        if (layout is null)
        {
            return WorkspaceLayoutSettings.Default;
        }

        return layout with
        {
            SchemaVersion = WorkspaceLayoutSettings.CurrentSchemaVersion,
            EditorLeftPanelWidth = Math.Clamp(layout.EditorLeftPanelWidth, 240, 520),
            EditorRightPanelWidth = Math.Clamp(layout.EditorRightPanelWidth, 230, 500),
            CurvesRightPanelWidth = Math.Clamp(layout.CurvesRightPanelWidth, 240, 500),
            Mode3DRightPanelWidth = Math.Clamp(layout.Mode3DRightPanelWidth, 220, 440)
        };
    }
}
