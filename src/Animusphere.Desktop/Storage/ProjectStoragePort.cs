using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.Storage;

/// <summary>Result of checking a Save-As target before the shell asks the user to confirm an overwrite.</summary>
public sealed record SaveTargetEvaluation(string FullPath, bool Exists);

/// <summary>
/// Project package storage (Task I). Implements the workspace port: Open validates and decodes a package, Save writes
/// one atomically; both maintain the recent-projects list. New/Close are workspace operations and need no storage.
/// All results are returned as <see cref="OperationResult{T}"/>; this class does not throw for I/O or format problems.
/// </summary>
public sealed class ProjectStoragePort : IProjectStoragePort
{
    private readonly ProjectStorageOptions _options;
    private readonly RecentProjectsStore _recent;

    public ProjectStoragePort(ProjectStorageOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.RecentFilesDirectory);
        _options = options;
        _recent = new RecentProjectsStore(options);
    }

    public bool IsAvailable => true;

    public string ModuleId => "I";

    public string UnavailableReasonKey => string.Empty;

    public Task<OperationResult<LoadedProjectPackage>> OpenAsync(string filePath, CancellationToken cancellationToken = default) =>
        GuardAsync<LoadedProjectPackage>(async () =>
        {
            string path = NormalizeOrThrow(filePath, requireExtension: true);
            cancellationToken.ThrowIfCancellationRequested();

            FileInfo info = new(path);
            if (!info.Exists)
            {
                throw new StoragePackageException(StorageDiagnosticCodes.FileNotFound, "The project file does not exist.");
            }

            if (info.Length > _options.Limits.MaxPackageFileBytes)
            {
                throw new StoragePackageException(
                    StorageDiagnosticCodes.FileTooLarge,
                    $"The file is {info.Length} bytes; the limit is {_options.Limits.MaxPackageFileBytes}.");
            }

            byte[] bytes;
            try
            {
                bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new StoragePackageException(StorageDiagnosticCodes.FileReadFailed, "The project file could not be read.", ex);
            }

            ReadPackage package = await Task.Run(() => ProjectPackageReader.Read(bytes, _options), cancellationToken).ConfigureAwait(false);

            var diagnostics = new List<Diagnostic>(package.Diagnostics);
            diagnostics.AddRange(await _recent.RecordAsync(path, package.ProjectName, _options.TimeProvider.GetUtcNow(), cancellationToken).ConfigureAwait(false));

            return OperationResult<LoadedProjectPackage>.Succeeded(
                new LoadedProjectPackage(
                    path, package.ProjectName, package.Manifest, package.Draft, package.Input,
                    package.Result, package.Selection, diagnostics)
                { CfsmManualAnnotations = package.CfsmManualAnnotations },
                diagnostics);
        });

    public Task<OperationResult<SavedProjectReceipt>> SaveAsync(SaveProjectRequest request, CancellationToken cancellationToken = default) =>
        GuardAsync<SavedProjectReceipt>(async () =>
        {
            ArgumentNullException.ThrowIfNull(request);
            string path = NormalizeOrThrow(request.TargetFilePath, requireExtension: true);
            string? directory = Path.GetDirectoryName(path);
            if (directory is null || !Directory.Exists(directory))
            {
                throw new StoragePackageException(StorageDiagnosticCodes.PathDirectoryMissing, "The target directory does not exist.");
            }

            if (Directory.Exists(path))
            {
                throw new StoragePackageException(StorageDiagnosticCodes.PathInvalid, "The target path is a directory.");
            }

            if (File.Exists(path) && !request.OverwriteExisting)
            {
                throw new StoragePackageException(
                    StorageDiagnosticCodes.OverwriteNotConfirmed,
                    "The target file exists and overwriting was not confirmed.");
            }

            DateTimeOffset now = _options.TimeProvider.GetUtcNow();
            BuiltPackage built = await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                BuiltPackage candidate = ProjectPackageWriter.Build(request, _options, now);

                // Pre-flight: the bytes about to replace the old file must pass the same validation as Open.
                try
                {
                    ProjectPackageReader.Read(candidate.Bytes, _options);
                }
                catch (StoragePackageException ex)
                {
                    throw new StoragePackageException(
                        StorageDiagnosticCodes.VerifyFailed,
                        $"The package built for saving failed validation ({ex.Code}: {ex.Message}); the original file was not modified.",
                        ex);
                }

                AtomicFileWriter.Write(path, candidate.Bytes, request.OverwriteExisting, cancellationToken);
                return candidate;
            }, cancellationToken).ConfigureAwait(false);

            var diagnostics = new List<Diagnostic>();
            diagnostics.AddRange(await _recent.RecordAsync(path, request.ProjectName, now, CancellationToken.None).ConfigureAwait(false));

            return OperationResult<SavedProjectReceipt>.Succeeded(
                new SavedProjectReceipt(path, built.InputSnapshotSha256, built.Manifest, now),
                diagnostics);
        });

    public async Task<OperationResult<IReadOnlyList<RecentProjectEntry>>> GetRecentProjectsAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            (IReadOnlyList<RecentProjectEntry> entries, IReadOnlyList<Diagnostic> diagnostics) =
                await _recent.GetAsync(cancellationToken).ConfigureAwait(false);
            return OperationResult<IReadOnlyList<RecentProjectEntry>>.Succeeded(entries, diagnostics);
        }
        catch (OperationCanceledException)
        {
            return OperationResult<IReadOnlyList<RecentProjectEntry>>.Cancelled(
                [Diagnostic.Create(StorageDiagnosticCodes.Cancelled, DiagnosticSeverity.Info, AnalysisStage.Storage, "The operation was cancelled.")]);
        }
    }

    /// <summary>Lets the shell decide whether to show an overwrite confirmation before calling Save.</summary>
    public OperationResult<SaveTargetEvaluation> EvaluateSaveTarget(string targetFilePath)
    {
        string? full = ProjectPathGuard.TryNormalize(
            targetFilePath, _options.Limits.MaxPathChars, requireExtension: true, out string? code, out string? reason);
        if (full is null)
        {
            return OperationResult<SaveTargetEvaluation>.Failed(
                [Diagnostic.Create(code!, DiagnosticSeverity.Error, AnalysisStage.Storage, reason!)]);
        }

        string? directory = Path.GetDirectoryName(full);
        if (directory is null || !Directory.Exists(directory))
        {
            return OperationResult<SaveTargetEvaluation>.Failed(
                [Diagnostic.Create(StorageDiagnosticCodes.PathDirectoryMissing, DiagnosticSeverity.Error, AnalysisStage.Storage, "The target directory does not exist.")]);
        }

        return OperationResult<SaveTargetEvaluation>.Succeeded(new SaveTargetEvaluation(full, File.Exists(full)));
    }

    public Task<OperationResult<IReadOnlyList<RecentProjectEntry>>> RemoveRecentProjectAsync(string filePath, CancellationToken cancellationToken = default) =>
        GuardAsync(async () =>
        {
            IReadOnlyList<Diagnostic> diagnostics = await _recent.RemoveAsync(filePath, cancellationToken).ConfigureAwait(false);
            return await GetRecentWithAsync(diagnostics, cancellationToken).ConfigureAwait(false);
        });

    public Task<OperationResult<IReadOnlyList<RecentProjectEntry>>> ClearRecentProjectsAsync(CancellationToken cancellationToken = default) =>
        GuardAsync(async () =>
        {
            IReadOnlyList<Diagnostic> diagnostics = await _recent.ClearAsync(cancellationToken).ConfigureAwait(false);
            return await GetRecentWithAsync(diagnostics, cancellationToken).ConfigureAwait(false);
        });

    private async Task<OperationResult<IReadOnlyList<RecentProjectEntry>>> GetRecentWithAsync(
        IReadOnlyList<Diagnostic> first,
        CancellationToken cancellationToken)
    {
        (IReadOnlyList<RecentProjectEntry> entries, IReadOnlyList<Diagnostic> more) = await _recent.GetAsync(cancellationToken).ConfigureAwait(false);
        return OperationResult<IReadOnlyList<RecentProjectEntry>>.Succeeded(entries, [.. first, .. more]);
    }

    private string NormalizeOrThrow(string? path, bool requireExtension) =>
        ProjectPathGuard.TryNormalize(path, _options.Limits.MaxPathChars, requireExtension, out string? code, out string? reason)
        ?? throw new StoragePackageException(code!, reason!);

    private static async Task<OperationResult<T>> GuardAsync<T>(Func<Task<OperationResult<T>>> operation)
    {
        try
        {
            return await operation().ConfigureAwait(false);
        }
        catch (StoragePackageException ex)
        {
            return OperationResult<T>.Failed([Diagnostic.Create(ex.Code, DiagnosticSeverity.Error, AnalysisStage.Storage, ex.Message)]);
        }
        catch (OperationCanceledException)
        {
            return OperationResult<T>.Cancelled(
                [Diagnostic.Create(StorageDiagnosticCodes.Cancelled, DiagnosticSeverity.Info, AnalysisStage.Storage, "The operation was cancelled; no file was changed.")]);
        }
    }
}
