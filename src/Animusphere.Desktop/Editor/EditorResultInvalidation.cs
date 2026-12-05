using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;

namespace Animusphere.Desktop.Editor;

public enum EditorResultFreshness
{
    /// <summary>No analysis result is attached to the current editor session.</summary>
    None = 0,

    /// <summary>Attached result matches the current canonical input hash.</summary>
    Current = 1,

    /// <summary>Input changed after the result was produced; result is stale and requires recalculation.</summary>
    Stale = 2
}

public sealed record EditorResultLifecycleSnapshot(
    EditorResultFreshness Freshness,
    string? AttachedCaseId,
    string? ResultInputHash,
    string? CurrentInputHash,
    ExecutionStatus LastExecutionStatus,
    VerificationStatus LastBenchmarkStatus,
    VerificationStatus LastEngineeringStatus,
    bool CanCarryForwardVerificationBadge,
    string StatusSummary,
    IReadOnlyList<string> InvalidationReasons);

/// <summary>
/// Tracks whether any previously loaded or computed <see cref="AnalysisResult"/> remains valid
/// for the current editor input. Any change to material, section geometry, discretization,
/// loading, analysis mode/length/terms, or precision immediately invalidates stale results
/// and strips carry-forward verification badges per docs/05-contracts.md.
/// </summary>
public sealed class EditorResultStateTracker
{
    private readonly List<string> _invalidationReasons = [];
    private AnalysisResult? _attachedResult;
    private string? _resultInputHash;
    private string? _currentInputHash;
    private EditorResultFreshness _freshness = EditorResultFreshness.None;

    public EditorResultFreshness Freshness => _freshness;

    public AnalysisResult? AttachedResult => _attachedResult;

    public string? ResultInputHash => _resultInputHash;

    public string? CurrentInputHash => _currentInputHash;

    public IReadOnlyList<string> InvalidationReasons => _invalidationReasons.AsReadOnly();

    /// <summary>
    /// Attaches a result snapshot produced for <paramref name="resultInputHash"/>.
    /// Does not execute any solver; intended for loaded project packages or future verified Task K runs.
    /// </summary>
    public EditorResultLifecycleSnapshot AttachResult(AnalysisResult result, string resultInputHash)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (string.IsNullOrWhiteSpace(resultInputHash))
        {
            throw new ArgumentException("Result input hash must be non-empty.", nameof(resultInputHash));
        }

        _attachedResult = result;
        _resultInputHash = resultInputHash;
        _invalidationReasons.Clear();

        if (_currentInputHash is not null &&
            !string.Equals(_currentInputHash, resultInputHash, StringComparison.Ordinal))
        {
            _freshness = EditorResultFreshness.Stale;
            _invalidationReasons.Add("Attached result hash does not match current editor input.");
        }
        else
        {
            _currentInputHash ??= resultInputHash;
            _freshness = EditorResultFreshness.Current;
        }

        return GetSnapshot();
    }

    /// <summary>
    /// Synchronizes freshness against the newly evaluated canonical input hash (or null when current inputs are invalid).
    /// </summary>
    public EditorResultLifecycleSnapshot EvaluateInputChange(string? currentInputHash, string? changeReason)
    {
        _currentInputHash = currentInputHash;

        if (_attachedResult is null || _resultInputHash is null)
        {
            _freshness = EditorResultFreshness.None;
            _invalidationReasons.Clear();
            return GetSnapshot();
        }

        if (currentInputHash is not null &&
            string.Equals(currentInputHash, _resultInputHash, StringComparison.Ordinal))
        {
            _freshness = EditorResultFreshness.Current;
            _invalidationReasons.Clear();
            return GetSnapshot();
        }

        _freshness = EditorResultFreshness.Stale;
        string reason = string.IsNullOrWhiteSpace(changeReason)
            ? (currentInputHash is null
                ? "Current input is invalid; previous result is stale and cannot be used."
                : "Canonical input hash changed; previous result is stale and requires recalculation.")
            : changeReason;

        if (!_invalidationReasons.Contains(reason, StringComparer.Ordinal))
        {
            _invalidationReasons.Add(reason);
        }

        return GetSnapshot();
    }

    /// <summary>
    /// Explicit invalidation notification when an editor field is modified.
    /// </summary>
    public EditorResultLifecycleSnapshot MarkModified(string changeReason)
    {
        if (string.IsNullOrWhiteSpace(changeReason))
        {
            throw new ArgumentException("Change reason must be non-empty.", nameof(changeReason));
        }

        if (_attachedResult is null)
        {
            return GetSnapshot();
        }

        _freshness = EditorResultFreshness.Stale;
        if (!_invalidationReasons.Contains(changeReason, StringComparer.Ordinal))
        {
            _invalidationReasons.Add(changeReason);
        }

        return GetSnapshot();
    }

    public EditorResultLifecycleSnapshot ClearResult()
    {
        _attachedResult = null;
        _resultInputHash = null;
        _freshness = EditorResultFreshness.None;
        _invalidationReasons.Clear();
        return GetSnapshot();
    }

    public EditorResultLifecycleSnapshot GetSnapshot()
    {
        if (_attachedResult is null)
        {
            return new EditorResultLifecycleSnapshot(
                Freshness: EditorResultFreshness.None,
                AttachedCaseId: null,
                ResultInputHash: null,
                CurrentInputHash: _currentInputHash,
                LastExecutionStatus: ExecutionStatus.NotRun,
                LastBenchmarkStatus: VerificationStatus.NotRun,
                LastEngineeringStatus: VerificationStatus.NotRun,
                CanCarryForwardVerificationBadge: false,
                StatusSummary: "No result attached (solver execution locked pending Tasks E/G-R/J/K/N).",
                InvalidationReasons: []);
        }

        bool isCurrent = _freshness == EditorResultFreshness.Current;
        string summary = isCurrent
            ? $"Result '{_attachedResult.CaseId}' matches current input hash ({ShortHash(_resultInputHash)})."
            : $"STALE: Result '{_attachedResult.CaseId}' is invalidated and requires recalculation " +
              $"(result hash {ShortHash(_resultInputHash)} vs current {ShortHash(_currentInputHash)}).";

        return new EditorResultLifecycleSnapshot(
            Freshness: _freshness,
            AttachedCaseId: _attachedResult.CaseId,
            ResultInputHash: _resultInputHash,
            CurrentInputHash: _currentInputHash,
            LastExecutionStatus: _attachedResult.ExecutionStatus,
            LastBenchmarkStatus: isCurrent ? _attachedResult.AlgorithmBenchmarkStatus : VerificationStatus.NotRun,
            LastEngineeringStatus: isCurrent ? _attachedResult.EngineeringAcceptanceStatus : VerificationStatus.NotRun,
            CanCarryForwardVerificationBadge: isCurrent &&
                _attachedResult.AlgorithmBenchmarkStatus == VerificationStatus.Passed &&
                _attachedResult.EngineeringAcceptanceStatus == VerificationStatus.Passed,
            StatusSummary: summary,
            InvalidationReasons: Array.AsReadOnly(_invalidationReasons.ToArray()));
    }

    private static string ShortHash(string? hash)
    {
        if (string.IsNullOrEmpty(hash))
        {
            return "<invalid>";
        }

        return hash.Length <= 12 ? hash : hash[..12];
    }
}
