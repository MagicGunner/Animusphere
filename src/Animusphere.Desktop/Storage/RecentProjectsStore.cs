using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.Storage;

internal sealed record RecentListDto(int Version, IReadOnlyList<RecentProjectEntry> Entries);

/// <summary>
/// Most-recently-used project list persisted as JSON. A corrupt or unreadable list is reported and ignored, never
/// thrown. Entries whose file no longer exists are hidden on read (not deleted, the drive may be offline).
/// Single-process safe; concurrent writers from several processes are last-writer-wins.
/// </summary>
internal sealed class RecentProjectsStore
{
    private const int ListVersion = 1;
    private readonly ProjectStorageOptions _options;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public RecentProjectsStore(ProjectStorageOptions options)
    {
        _options = options;
    }

    private string ListPath => Path.Combine(_options.RecentFilesDirectory, ProjectStorageOptions.RecentFileName);

    public async Task<(IReadOnlyList<RecentProjectEntry> Entries, IReadOnlyList<Diagnostic> Diagnostics)> GetAsync(
        CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var diagnostics = new List<Diagnostic>();
            List<RecentProjectEntry> all = LoadAll(diagnostics);
            var visible = new List<RecentProjectEntry>(all.Count);
            foreach (RecentProjectEntry e in all)
            {
                if (File.Exists(e.FilePath))
                {
                    visible.Add(e);
                }
                else
                {
                    diagnostics.Add(Diagnostic.Create(
                        StorageDiagnosticCodes.RecentEntryMissing, DiagnosticSeverity.Info, AnalysisStage.Storage,
                        $"Recent project '{e.DisplayName}' no longer exists and is hidden.", entityId: e.FilePath));
                }
            }

            return (visible, diagnostics);
        }
        finally
        {
            _gate.Release();
        }
    }

    public Task<IReadOnlyList<Diagnostic>> RecordAsync(string filePath, string displayName, DateTimeOffset openedUtc, CancellationToken cancellationToken) =>
        MutateAsync(list =>
        {
            list.RemoveAll(e => ProjectPathGuard.PathComparer.Equals(e.FilePath, filePath));
            list.Insert(0, new RecentProjectEntry(filePath, displayName, openedUtc));
        }, cancellationToken);

    public Task<IReadOnlyList<Diagnostic>> RemoveAsync(string filePath, CancellationToken cancellationToken) =>
        MutateAsync(list => list.RemoveAll(e => ProjectPathGuard.PathComparer.Equals(e.FilePath, filePath)), cancellationToken);

    public Task<IReadOnlyList<Diagnostic>> ClearAsync(CancellationToken cancellationToken) =>
        MutateAsync(list => list.Clear(), cancellationToken);

    private async Task<IReadOnlyList<Diagnostic>> MutateAsync(Action<List<RecentProjectEntry>> change, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var diagnostics = new List<Diagnostic>();
            List<RecentProjectEntry> list = LoadAll(diagnostics);
            change(list);
            int max = Math.Max(1, _options.MaxRecentCount);
            if (list.Count > max)
            {
                list.RemoveRange(max, list.Count - max);
            }

            try
            {
                Directory.CreateDirectory(_options.RecentFilesDirectory);
                byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(
                    new RecentListDto(ListVersion, list), PackageJson.CreateOptions(_options.Limits.MaxJsonDepth));
                AtomicFileWriter.Write(ListPath, bytes, overwrite: true, cancellationToken);
            }
            catch (Exception ex) when (ex is StoragePackageException or IOException or UnauthorizedAccessException)
            {
                diagnostics.Add(Diagnostic.Create(
                    StorageDiagnosticCodes.RecentListWriteFailed, DiagnosticSeverity.Warning, AnalysisStage.Storage,
                    "The recent-projects list could not be saved."));
            }

            return diagnostics;
        }
        finally
        {
            _gate.Release();
        }
    }

    private List<RecentProjectEntry> LoadAll(List<Diagnostic> diagnostics)
    {
        var result = new List<RecentProjectEntry>();
        try
        {
            if (!File.Exists(ListPath))
            {
                return result;
            }

            if (new FileInfo(ListPath).Length > _options.Limits.MaxRecentFileBytes)
            {
                throw new JsonException("The recent list is too large.");
            }

            RecentListDto? dto = JsonSerializer.Deserialize<RecentListDto>(
                File.ReadAllBytes(ListPath), PackageJson.CreateOptions(_options.Limits.MaxJsonDepth));
            if (dto is null || dto.Version != ListVersion)
            {
                throw new JsonException("Unsupported recent list version.");
            }

            foreach (RecentProjectEntry e in dto.Entries)
            {
                string? full = ProjectPathGuard.TryNormalize(e.FilePath, _options.Limits.MaxPathChars, true, out _, out _);
                if (full is null || string.IsNullOrWhiteSpace(e.DisplayName) ||
                    result.Any(x => ProjectPathGuard.PathComparer.Equals(x.FilePath, full)))
                {
                    continue;
                }

                result.Add(e with { FilePath = full });
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            result.Clear();
            diagnostics.Add(Diagnostic.Create(
                StorageDiagnosticCodes.RecentListCorrupt, DiagnosticSeverity.Warning, AnalysisStage.Storage,
                "The recent-projects list is unreadable and was ignored."));
        }

        return result;
    }
}
