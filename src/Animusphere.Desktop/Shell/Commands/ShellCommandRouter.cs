using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.Shell.Commands;

public enum ShellCommandId
{
    FileNew = 0,
    FileOpen = 1,
    FileSave = 2,
    FileSaveAs = 3,
    FileClose = 4,
    FileExit = 5,
    ReferenceImport = 6,
    ReferenceReload = 7,
    ReferenceCopyToEditable = 8,

    ViewShowEditor = 10,
    ViewShowCurves = 11,
    ViewShowMode3D = 12,
    ViewShowReference = 13,
    ViewShowDiagnostics = 14,

    AnalysisRunSingle = 20,
    AnalysisRunBatch = 21,
    AnalysisInspectCapabilities = 22,

    PreferencesSetLanguageZhCn = 30,
    PreferencesSetLanguageEn = 31,
    PreferencesToggleLanguage = 32,
    PreferencesSetThemeLight = 33,
    PreferencesSetThemeDark = 34,
    PreferencesSetThemeSystem = 35,

    WorkspaceClearSelection = 40,
    WorkspaceCancelActiveOperations = 41
}

public sealed record ShellCommandDescriptor(
    ShellCommandId Id,
    string TitleKey,
    bool IsAnalysisCommand,
    bool IsPermanentlyLocked);

public sealed record ShellCommandExecutionResult(
    ShellCommandId CommandId,
    ExecutionStatus Status,
    string? DiagnosticCode,
    string Message,
    IReadOnlyList<Diagnostic> Diagnostics)
{
    public bool IsSuccess => Status == ExecutionStatus.Completed;
}

public sealed class ShellCommandExecutedEventArgs : EventArgs
{
    public ShellCommandExecutedEventArgs(ShellCommandExecutionResult result)
    {
        Result = result;
    }

    public ShellCommandExecutionResult Result { get; }
}

/// <summary>
/// Centralized desktop shell command router.
/// Routes menu, toolbar, keyboard, and programmatic invocations uniformly while enforcing
/// multi-entry analysis lock checks via <see cref="IFsmAnalysisService"/>.
/// </summary>
public interface IShellCommandRouter
{
    IReadOnlyList<ShellCommandDescriptor> RegisteredCommands { get; }
    event EventHandler<ShellCommandExecutedEventArgs>? CommandExecuted;

    void Register(
        ShellCommandDescriptor descriptor,
        Func<object?, CancellationToken, Task<ShellCommandExecutionResult>> handler,
        Func<object?, bool>? canExecute = null);

    bool CanExecute(ShellCommandId commandId, object? parameter = null);

    Task<ShellCommandExecutionResult> ExecuteAsync(
        ShellCommandId commandId,
        object? parameter = null,
        AnalysisInvocationOrigin? invocationOrigin = null,
        CancellationToken cancellationToken = default);
}

public sealed class ShellCommandRouter : IShellCommandRouter
{
    private sealed record RegisteredEntry(
        ShellCommandDescriptor Descriptor,
        Func<object?, CancellationToken, Task<ShellCommandExecutionResult>> Handler,
        Func<object?, bool>? CanExecutePredicate);

    private readonly IFsmAnalysisService _analysisService;
    private readonly IActiveProjectWorkspace _workspace;
    private readonly Dictionary<ShellCommandId, RegisteredEntry> _entries = [];

    public ShellCommandRouter(
        IFsmAnalysisService analysisService,
        IActiveProjectWorkspace workspace)
    {
        ArgumentNullException.ThrowIfNull(analysisService);
        ArgumentNullException.ThrowIfNull(workspace);
        _analysisService = analysisService;
        _workspace = workspace;
    }

    public IReadOnlyList<ShellCommandDescriptor> RegisteredCommands =>
        Array.AsReadOnly(_entries.Values.Select(e => e.Descriptor).OrderBy(d => d.Id).ToArray());

    public event EventHandler<ShellCommandExecutedEventArgs>? CommandExecuted;

    public void Register(
        ShellCommandDescriptor descriptor,
        Func<object?, CancellationToken, Task<ShellCommandExecutionResult>> handler,
        Func<object?, bool>? canExecute = null)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        ArgumentNullException.ThrowIfNull(handler);
        _entries[descriptor.Id] = new RegisteredEntry(descriptor, handler, canExecute);
    }

    public bool CanExecute(ShellCommandId commandId, object? parameter = null)
    {
        if (!_entries.TryGetValue(commandId, out RegisteredEntry? entry))
        {
            return false;
        }

        if (entry.Descriptor.IsAnalysisCommand)
        {
            AnalysisAdmissionDecision admission = _analysisService.EvaluateAdmission(
                AnalysisInvocationOrigin.CommandRouter,
                _workspace.Editor.ValidationSummary.FrozenSnapshot?.AnalysisInput,
                _workspace.CurrentSnapshot);
            if (!admission.IsAllowed)
            {
                return false;
            }
        }

        return entry.CanExecutePredicate?.Invoke(parameter) ?? true;
    }

    public async Task<ShellCommandExecutionResult> ExecuteAsync(
        ShellCommandId commandId,
        object? parameter = null,
        AnalysisInvocationOrigin? invocationOrigin = null,
        CancellationToken cancellationToken = default)
    {
        if (!_entries.TryGetValue(commandId, out RegisteredEntry? entry))
        {
            var missingDiag = Diagnostic.Create(
                WorkspaceDiagnosticCodes.CommandNotRegistered,
                DiagnosticSeverity.Error,
                AnalysisStage.InputValidation,
                $"Shell command '{commandId}' is not registered.");
            var missingResult = new ShellCommandExecutionResult(
                commandId,
                ExecutionStatus.Failed,
                WorkspaceDiagnosticCodes.CommandNotRegistered,
                missingDiag.Reason,
                [missingDiag]);
            CommandExecuted?.Invoke(this, new ShellCommandExecutedEventArgs(missingResult));
            return missingResult;
        }

        // Multi-entry lock enforcement: even direct ExecuteAsync calls on analysis commands
        // must hit IFsmAnalysisService and record the blocked attempt in the audit chain.
        if (entry.Descriptor.IsAnalysisCommand)
        {
            AnalysisInvocationOrigin effectiveOrigin = invocationOrigin ?? AnalysisInvocationOrigin.CommandRouter;
            AnalysisInput? snapshotInput = _workspace.Editor.ValidationSummary.FrozenSnapshot?.AnalysisInput;
            AnalysisAdmissionDecision admission = _analysisService.EvaluateAdmission(
                effectiveOrigin,
                snapshotInput,
                _workspace.CurrentSnapshot);

            if (!admission.IsAllowed)
            {
                if (snapshotInput is not null)
                {
                    if (commandId == ShellCommandId.AnalysisRunBatch)
                    {
                        _ = await _analysisService.RunBatchAnalysisAsync(
                            new BatchAnalysisRequest([snapshotInput]),
                            effectiveOrigin,
                            progress: null,
                            cancellationToken: cancellationToken);
                    }
                    else
                    {
                        _ = await _analysisService.RunSingleAnalysisAsync(
                            snapshotInput,
                            effectiveOrigin,
                            progress: null,
                            cancellationToken: cancellationToken);
                    }
                }

                var lockedResult = new ShellCommandExecutionResult(
                    commandId,
                    ExecutionStatus.Failed,
                    admission.Code,
                    admission.Reason,
                    admission.Diagnostics);
                CommandExecuted?.Invoke(this, new ShellCommandExecutedEventArgs(lockedResult));
                return lockedResult;
            }
        }

        ShellCommandExecutionResult result = await entry.Handler(parameter, cancellationToken);
        CommandExecuted?.Invoke(this, new ShellCommandExecutedEventArgs(result));
        return result;
    }
}
