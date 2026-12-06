using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Shell.Localization;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.Shell.Settings;

public enum ShellThemePreference
{
    System = 0,
    Light = 1,
    Dark = 2
}

/// <summary>
/// Persisted desktop shell user preferences per ADR-0008.
/// Strictly stores UI language, theme preference, and optional recent path list.
/// Contains NO solver unlock flag and can NEVER unlock ordinary FSM execution.
/// </summary>
public sealed record ShellSettings(
    int SchemaVersion,
    string LanguageCode,
    ShellThemePreference Theme,
    IReadOnlyList<string> RecentProjectPaths)
{
    public const int CurrentSchemaVersion = 1;
    public const int MaxRecentProjects = 10;

    public static ShellSettings Default { get; } = new(
        SchemaVersion: CurrentSchemaVersion,
        LanguageCode: ShellStringResources.ZhCn,
        Theme: ShellThemePreference.System,
        RecentProjectPaths: []);
}

public sealed record ShellSettingsLoadResult(
    ShellSettings Settings,
    bool LoadedFromDisk,
    IReadOnlyList<Diagnostic> Diagnostics);

public interface IShellSettingsStore
{
    string SettingsFilePath { get; }
    ShellSettingsLoadResult Load();
    OperationResult<ShellSettings> Save(ShellSettings settings);
}

/// <summary>
/// Atomic JSON settings store (write temp file -> flush -> parse-verify -> atomic replace).
/// Rejects/ignores any manually injected solver-unlock properties and falls back safely on corrupt JSON.
/// </summary>
public sealed class JsonShellSettingsStore : IShellSettingsStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    private static readonly HashSet<string> KnownAllowedProperties = new(StringComparer.OrdinalIgnoreCase)
    {
        "schemaVersion",
        "languageCode",
        "theme",
        "recentProjectPaths"
    };

    private sealed class SettingsDto
    {
        public int SchemaVersion { get; set; } = ShellSettings.CurrentSchemaVersion;
        public string? LanguageCode { get; set; }
        public ShellThemePreference Theme { get; set; } = ShellThemePreference.System;
        public List<string>? RecentProjectPaths { get; set; }
    }

    public JsonShellSettingsStore(string? settingsFilePath = null)
    {
        SettingsFilePath = string.IsNullOrWhiteSpace(settingsFilePath)
            ? GetDefaultSettingsPath()
            : Path.GetFullPath(settingsFilePath);
    }

    public string SettingsFilePath { get; }

    public static string GetDefaultSettingsPath()
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localAppData))
        {
            localAppData = AppContext.BaseDirectory;
        }

        return Path.Combine(localAppData, "Animusphere", "shell-settings.json");
    }

    public ShellSettingsLoadResult Load()
    {
        if (!File.Exists(SettingsFilePath))
        {
            return new ShellSettingsLoadResult(ShellSettings.Default, LoadedFromDisk: false, Diagnostics: []);
        }

        var diagnostics = new List<Diagnostic>();
        try
        {
            string json = File.ReadAllText(SettingsFilePath, Encoding.UTF8);
            using JsonDocument doc = JsonDocument.Parse(json);

            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                diagnostics.Add(Diagnostic.Create(
                    WorkspaceDiagnosticCodes.SettingsCorruptFallback,
                    DiagnosticSeverity.Warning,
                    AnalysisStage.Storage,
                    "Settings file root was not a JSON object; restored default shell preferences."));
                return new ShellSettingsLoadResult(ShellSettings.Default, LoadedFromDisk: false, Array.AsReadOnly(diagnostics.ToArray()));
            }

            // Detect and ignore any manually injected solver/analysis unlock flags.
            foreach (JsonProperty prop in doc.RootElement.EnumerateObject())
            {
                if (!KnownAllowedProperties.Contains(prop.Name))
                {
                    diagnostics.Add(Diagnostic.Create(
                        WorkspaceDiagnosticCodes.SettingsTamperedUnlockIgnored,
                        DiagnosticSeverity.Warning,
                        AnalysisStage.Storage,
                        $"Ignored unrecognized settings property '{prop.Name}'. User settings cannot unlock solver execution."));
                }
            }

            SettingsDto? dto = JsonSerializer.Deserialize<SettingsDto>(json, SerializerOptions);
            if (dto is null)
            {
                diagnostics.Add(Diagnostic.Create(
                    WorkspaceDiagnosticCodes.SettingsCorruptFallback,
                    DiagnosticSeverity.Warning,
                    AnalysisStage.Storage,
                    "Settings file deserialized to null; restored default shell preferences."));
                return new ShellSettingsLoadResult(ShellSettings.Default, LoadedFromDisk: false, Array.AsReadOnly(diagnostics.ToArray()));
            }

            string normalizedLang = ShellStringResources.NormalizeCulture(dto.LanguageCode);
            ShellThemePreference normalizedTheme = Enum.IsDefined(dto.Theme) ? dto.Theme : ShellThemePreference.System;
            string[] recent = (dto.RecentProjectPaths ?? [])
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Select(p => p.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(ShellSettings.MaxRecentProjects)
                .ToArray();

            var settings = new ShellSettings(
                SchemaVersion: ShellSettings.CurrentSchemaVersion,
                LanguageCode: normalizedLang,
                Theme: normalizedTheme,
                RecentProjectPaths: Array.AsReadOnly(recent));

            return new ShellSettingsLoadResult(settings, LoadedFromDisk: true, Array.AsReadOnly(diagnostics.ToArray()));
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            diagnostics.Add(Diagnostic.Create(
                WorkspaceDiagnosticCodes.SettingsCorruptFallback,
                DiagnosticSeverity.Warning,
                AnalysisStage.Storage,
                $"Failed to read shell settings ({ex.Message}); restored default preferences."));
            return new ShellSettingsLoadResult(ShellSettings.Default, LoadedFromDisk: false, Array.AsReadOnly(diagnostics.ToArray()));
        }
    }

    public OperationResult<ShellSettings> Save(ShellSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        string normalizedLang = ShellStringResources.NormalizeCulture(settings.LanguageCode);
        ShellThemePreference normalizedTheme = Enum.IsDefined(settings.Theme) ? settings.Theme : ShellThemePreference.System;
        string[] recent = (settings.RecentProjectPaths ?? [])
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => p.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(ShellSettings.MaxRecentProjects)
            .ToArray();

        var sanitized = new ShellSettings(
            SchemaVersion: ShellSettings.CurrentSchemaVersion,
            LanguageCode: normalizedLang,
            Theme: normalizedTheme,
            RecentProjectPaths: Array.AsReadOnly(recent));

        var dto = new SettingsDto
        {
            SchemaVersion = sanitized.SchemaVersion,
            LanguageCode = sanitized.LanguageCode,
            Theme = sanitized.Theme,
            RecentProjectPaths = [.. sanitized.RecentProjectPaths]
        };

        string? directory = Path.GetDirectoryName(SettingsFilePath);
        string tempPath = $"{SettingsFilePath}.{Guid.NewGuid():N}.tmp";

        try
        {
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string json = JsonSerializer.Serialize(dto, SerializerOptions);

            // Step 1: write temp file and flush to disk.
            using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
            {
                writer.Write(json);
                writer.Flush();
                stream.Flush(flushToDisk: true);
            }

            // Step 2: read-back & parse validation before replacing target file.
            string readBack = File.ReadAllText(tempPath, Encoding.UTF8);
            using (JsonDocument verified = JsonDocument.Parse(readBack))
            {
                if (verified.RootElement.ValueKind != JsonValueKind.Object)
                {
                    throw new InvalidDataException("Written settings temp file failed JSON object verification.");
                }
            }

            // Step 3: atomic replace.
            File.Move(tempPath, SettingsFilePath, overwrite: true);
            return OperationResult<ShellSettings>.Succeeded(sanitized);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            TryDeleteSilently(tempPath);
            return OperationResult<ShellSettings>.Failed([
                Diagnostic.Create(
                    WorkspaceDiagnosticCodes.SettingsSaveFailed,
                    DiagnosticSeverity.Error,
                    AnalysisStage.Storage,
                    $"Atomic save of shell settings failed ({ex.Message}); previous settings preserved.")
            ]);
        }
    }

    private static void TryDeleteSilently(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Best-effort cleanup of temp file.
        }
    }
}
