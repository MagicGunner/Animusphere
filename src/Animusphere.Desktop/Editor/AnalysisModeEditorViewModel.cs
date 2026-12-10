using System.Globalization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Longitudinal;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.Editor;

/// <summary>
/// Editor ViewModel strictly separating the two v1 CUFSM analysis entries:
/// (1) Signature Curve: half-wavelength sweep a (mm), locked to S-S and m = [1].
/// (2) General Boundary Conditions Member Analysis: physical member length L (mm),
///     selectable end condition (S-S, C-C, S-C), and explicit positive integer longitudinal term set.
/// </summary>
public sealed class AnalysisModeEditorViewModel : ObservableEditorObject
{
    private static readonly IReadOnlyList<AnalysisType> SupportedAnalysisTypes = Array.AsReadOnly([
        AnalysisType.GeneralBoundaryMember,
        AnalysisType.SignatureCurve
    ]);

    private static readonly IReadOnlyList<EndConditionKind> SupportedEndConditions = Array.AsReadOnly([
        EndConditionKind.SimplySupported,
        EndConditionKind.ClampedClamped,
        EndConditionKind.SimplySupportedClamped
    ]);

    private static readonly IReadOnlyList<LengthDisplayUnit> SupportedLengthUnits = Array.AsReadOnly([
        LengthDisplayUnit.Millimeter,
        LengthDisplayUnit.Meter
    ]);

    private static readonly IReadOnlyList<double> StandardSt170MemberLengthsMm = Array.AsReadOnly([
        3_000.0, 4_000.0, 5_000.0, 6_000.0, 7_000.0, 8_000.0, 9_000.0
    ]);

    private readonly EditorLabels _labels;
    private AnalysisType _selectedAnalysisType = AnalysisType.GeneralBoundaryMember;

    // Signature Curve (Half-Wavelength a, locked S-S, m = [1]) — completely isolated from Member Length L
    private LengthDisplayUnit _halfWavelengthUnit = LengthDisplayUnit.Millimeter;
    private string _halfWavelengthsText = "50, 100, 200, 500, 1000, 2000, 5000";
    private string _logSweepMinText = "40";
    private string _logSweepMaxText = "10000";
    private string _logSweepPointCountText = "48";

    // General Boundary Member Analysis (Physical Length L, S-S / C-C / S-C, m-set)
    private LengthDisplayUnit _memberLengthUnit = LengthDisplayUnit.Millimeter;
    private string _memberLengthText = "6000";
    private EndConditionKind _memberEndCondition = EndConditionKind.SimplySupported;
    private string _longitudinalTermsText = "1, 2, 3, 4, 5";

    // Solver precision options
    private string _requestedModeCountText = "10";
    private bool _includeClusterCompletion = true;
    private string _normalizedResidualToleranceText = "1E-08";
    private string _symmetryToleranceText = "1E-10";
    private string _positiveEigenvalueFloorText = "1E-12";

    private SignatureSweepSpecification? _validatedSignatureSweep;
    private MemberAnalysisSpecification? _validatedMemberAnalysis;
    private SolverPrecisionOptions? _validatedPrecision;
    private IReadOnlyList<Diagnostic> _diagnostics = [];
    private bool _suppressChangeNotification;
    private bool _hasPendingLogSweepEdits;
    private string _logSweepErrorNotice = string.Empty;

    public AnalysisModeEditorViewModel(EditorLabels? labels = null)
    {
        _labels = labels ?? new EditorLabels();
        _labels.PropertyChanged += OnLabelsChanged;
        GenerateLogHalfWavelengthsCommand = new EditorRelayCommand(GenerateLogHalfWavelengths);
        CanonicalizeTermsCommand = new EditorRelayCommand(() => _ = CanonicalizeLongitudinalTermsLikeMsort());
        Revalidate(notifyParent: false, changeReason: null);
    }

    public event EventHandler<string>? InputChanged;

    public IReadOnlyList<AnalysisType> AvailableAnalysisTypes => SupportedAnalysisTypes;

    public IReadOnlyList<EndConditionKind> AvailableEndConditions => SupportedEndConditions;

    public IReadOnlyList<LengthDisplayUnit> AvailableLengthUnits => SupportedLengthUnits;

    public IReadOnlyList<double> StandardSt170LengthsMm => StandardSt170MemberLengthsMm;

    public EditorRelayCommand GenerateLogHalfWavelengthsCommand { get; }

    public EditorRelayCommand CanonicalizeTermsCommand { get; }

    public string HalfWavelengthSeparationNotice => _labels.Text(EditorKeys.NoticeHalfWavelength);

    public string HalfWavelengthMeaningNotice => _labels.Text(EditorKeys.AnalysisHalfWavelengthMeaning);

    public double SignedScanMinHalfWavelengthMm => 40.0;

    public double SignedScanMaxHalfWavelengthMm => SignatureScanPlanner.MaximumHalfWavelengthMm;

    public string SignedScanLimitNotice => _labels.Format(
        EditorKeys.K2R32SignedScanLimitFormat,
        SignatureScanPlanner.MaximumHalfWavelengthMm,
        SignatureScanPlanner.MaximumInitialPoints,
        SignatureScanPlanner.MaximumPoints,
        SignatureScanPlanner.MaximumRefinementPasses);

    public bool HasScanRangeBoundaryAlert
    {
        get
        {
            if (!IsSignatureCurveMode)
            {
                return false;
            }

            if (_validatedSignatureSweep is not { HalfWavelengthsMm: { Count: > 0 } values })
            {
                return true;
            }

            return !SignatureScanPlanner.CheckInitialLengths(values);
        }
    }

    public string ScanRangeBoundaryNotice
    {
        get
        {
            if (!IsSignatureCurveMode)
            {
                return string.Empty;
            }

            if (_validatedSignatureSweep is not { HalfWavelengthsMm: { Count: > 0 } values })
            {
                return _labels.Format(
                    EditorKeys.K2R32RangeBoundaryCountOrOrderFormat,
                    SignatureScanPlanner.MaximumInitialPoints,
                    0);
            }

            double minA = values.Min();
            double maxA = values.Max();
            double signedMax = SignedScanMaxHalfWavelengthMm;
            double signedMin = SignedScanMinHalfWavelengthMm;

            if (maxA > signedMax)
            {
                return _labels.Format(
                    EditorKeys.K2R32RangeBoundaryExceedsUpperFormat,
                    maxA.ToString("G12", CultureInfo.InvariantCulture),
                    signedMax.ToString("G12", CultureInfo.InvariantCulture));
            }

            if (minA < signedMin)
            {
                return _labels.Format(
                    EditorKeys.K2R32RangeBoundaryBelowLowerFormat,
                    minA.ToString("G12", CultureInfo.InvariantCulture));
            }

            if (!SignatureScanPlanner.CheckInitialLengths(values))
            {
                return _labels.Format(
                    EditorKeys.K2R32RangeBoundaryCountOrOrderFormat,
                    SignatureScanPlanner.MaximumInitialPoints,
                    values.Count);
            }

            bool atUpper = Math.Abs(maxA - signedMax) <= 1e-9 * Math.Max(1.0, signedMax);
            return _labels.Format(
                atUpper ? EditorKeys.K2R32RangeBoundaryAtUpperFormat : EditorKeys.K2R32RangeBoundaryWithinSignedFormat,
                minA.ToString("G12", CultureInfo.InvariantCulture),
                maxA.ToString("G12", CultureInfo.InvariantCulture),
                signedMax.ToString("G12", CultureInfo.InvariantCulture));
        }
    }

    public string PhysicalMemberSeparationNotice => _labels.Text(EditorKeys.NoticePhysicalMember);

    public string SignatureLockedEndConditionLabel => _labels.Text(EditorKeys.AnalysisSigLockedEnd);

    public string SignatureLockedTermsLabel => _labels.Text(EditorKeys.AnalysisSigLockedTerms);

    public AnalysisType SelectedAnalysisType
    {
        get => _selectedAnalysisType;
        set
        {
            if (SetProperty(ref _selectedAnalysisType, value))
            {
                OnPropertyChanged(nameof(IsSignatureCurveMode));
                OnPropertyChanged(nameof(IsMemberAnalysisMode));
                OnPropertyChanged(nameof(ActiveLengthParameterKind));
                Revalidate(notifyParent: true, changeReason: $"Analysis mode switched to {value}.");
                RaiseLogSweepStateProperties();
            }
        }
    }

    public bool IsSignatureCurveMode => _selectedAnalysisType == AnalysisType.SignatureCurve;

    public bool IsMemberAnalysisMode => _selectedAnalysisType == AnalysisType.GeneralBoundaryMember;

    public LengthParameterKind ActiveLengthParameterKind =>
        _selectedAnalysisType == AnalysisType.SignatureCurve
            ? LengthParameterKind.HalfWavelength
            : LengthParameterKind.PhysicalMemberLength;

    public LengthDisplayUnit HalfWavelengthUnit
    {
        get => _halfWavelengthUnit;
        set
        {
            if (_halfWavelengthUnit == value)
            {
                return;
            }

            LengthDisplayUnit previous = _halfWavelengthUnit;
            _halfWavelengthUnit = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HalfWavelengthUnitSymbol));

            _suppressChangeNotification = true;
            try
            {
                if (EditorInputParsing.TryParseHalfWavelengthListMm(_halfWavelengthsText, previous, out IReadOnlyList<double> canonicalList, out _))
                {
                    _halfWavelengthsText = string.Join(
                        ", ",
                        canonicalList.Select(mm => EditorInputParsing.FormatNumber(EditorUnitConverter.FromCanonicalLengthMm(mm, value))));
                    OnPropertyChanged(nameof(HalfWavelengthsText));
                }

                ConvertLengthField(ref _logSweepMinText, previous, value, nameof(LogSweepMinText));
                ConvertLengthField(ref _logSweepMaxText, previous, value, nameof(LogSweepMaxText));
            }
            finally
            {
                _suppressChangeNotification = false;
            }

            Revalidate(notifyParent: true, changeReason: null);
            RaiseLogSweepStateProperties();
        }
    }

    public string HalfWavelengthUnitSymbol => EditorUnitConverter.GetSymbol(_halfWavelengthUnit);

    public string HalfWavelengthsText
    {
        get => _halfWavelengthsText;
        set
        {
            if (SetProperty(ref _halfWavelengthsText, value ?? string.Empty))
            {
                _hasPendingLogSweepEdits = false;
                _logSweepErrorNotice = string.Empty;
                Revalidate(notifyParent: true, changeReason: "Signature Curve half-wavelength list changed.");
                RaiseLogSweepStateProperties();
            }
        }
    }

    public string LogSweepMinText
    {
        get => _logSweepMinText;
        set
        {
            if (SetProperty(ref _logSweepMinText, value ?? string.Empty))
            {
                OnLogSweepSettingEdited();
            }
        }
    }

    public string LogSweepMaxText
    {
        get => _logSweepMaxText;
        set
        {
            if (SetProperty(ref _logSweepMaxText, value ?? string.Empty))
            {
                OnLogSweepSettingEdited();
            }
        }
    }

    public string LogSweepPointCountText
    {
        get => _logSweepPointCountText;
        set
        {
            if (SetProperty(ref _logSweepPointCountText, value ?? string.Empty))
            {
                OnLogSweepSettingEdited();
            }
        }
    }

    public bool DoesLogSweepMatchActiveList
    {
        get
        {
            if (_validatedSignatureSweep is not { HalfWavelengthsMm: { Count: >= 2 } activeList })
            {
                return false;
            }

            if (!TryParseLogSweepParametersMm(out double minMm, out double maxMm, out int count) ||
                count != activeList.Count)
            {
                return false;
            }

            if (!EditorInputParsing.TryGenerateLogHalfWavelengthsMm(minMm, maxMm, count, out IReadOnlyList<double> expectedMm, out _) ||
                expectedMm.Count != activeList.Count)
            {
                return false;
            }

            for (int i = 0; i < count; i++)
            {
                double tol = 1e-6 * Math.Max(1.0, Math.Abs(expectedMm[i]));
                if (Math.Abs(activeList[i] - expectedMm[i]) > tol)
                {
                    return false;
                }
            }

            return true;
        }
    }

    public bool HasUnappliedLogSweepSettings =>
        IsSignatureCurveMode &&
        _hasPendingLogSweepEdits &&
        !DoesLogSweepMatchActiveList;

    public string UnappliedLogSweepNotice => HasUnappliedLogSweepSettings
        ? _labels.Format(
            EditorKeys.AnalysisUnappliedLogSweepFormat,
            string.IsNullOrWhiteSpace(_logSweepMinText) ? "—" : _logSweepMinText.Trim(),
            string.IsNullOrWhiteSpace(_logSweepMaxText) ? "—" : _logSweepMaxText.Trim(),
            HalfWavelengthUnitSymbol,
            string.IsNullOrWhiteSpace(_logSweepPointCountText) ? "—" : _logSweepPointCountText.Trim(),
            _validatedSignatureSweep?.HalfWavelengthsMm.Count ?? 0)
        : string.Empty;

    public bool HasLogSweepError => IsSignatureCurveMode && !string.IsNullOrWhiteSpace(_logSweepErrorNotice);

    public string LogSweepErrorNotice => _logSweepErrorNotice;

    public string ActiveHalfWavelengthSummary
    {
        get
        {
            if (_validatedSignatureSweep is not { HalfWavelengthsMm: { Count: > 0 } values })
            {
                return _labels.Text(EditorKeys.AnalysisCanonicalInvalid);
            }

            double minA = values.Min();
            double maxA = values.Max();
            string kind = _labels.Text(DoesLogSweepMatchActiveList
                ? EditorKeys.AnalysisActiveSweepKindLog
                : EditorKeys.AnalysisActiveSweepKindExplicit);
            return _labels.Format(
                EditorKeys.AnalysisActiveSweepListFormat,
                values.Count,
                minA.ToString("G12", CultureInfo.InvariantCulture),
                maxA.ToString("G12", CultureInfo.InvariantCulture),
                kind);
        }
    }

    public LengthDisplayUnit MemberLengthUnit
    {
        get => _memberLengthUnit;
        set
        {
            if (_memberLengthUnit == value)
            {
                return;
            }

            LengthDisplayUnit previous = _memberLengthUnit;
            _memberLengthUnit = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(MemberLengthUnitSymbol));

            _suppressChangeNotification = true;
            try
            {
                ConvertLengthField(ref _memberLengthText, previous, value, nameof(MemberLengthText));
            }
            finally
            {
                _suppressChangeNotification = false;
            }

            Revalidate(notifyParent: true, changeReason: null);
        }
    }

    public string MemberLengthUnitSymbol => EditorUnitConverter.GetSymbol(_memberLengthUnit);

    public string MemberLengthText
    {
        get => _memberLengthText;
        set
        {
            if (SetProperty(ref _memberLengthText, value ?? string.Empty))
            {
                Revalidate(notifyParent: true, changeReason: "Physical member length L changed.");
            }
        }
    }

    public EndConditionKind MemberEndCondition
    {
        get => _memberEndCondition;
        set
        {
            if (SetProperty(ref _memberEndCondition, value))
            {
                OnPropertyChanged(nameof(EndConditionOrientationNote));
                Revalidate(notifyParent: true, changeReason: $"Member end condition changed to {value}.");
            }
        }
    }

    public string EndConditionOrientationNote => _memberEndCondition switch
    {
        EndConditionKind.SimplySupported => _labels.Text(EditorKeys.AnalysisBcNoteSs),
        EndConditionKind.ClampedClamped => _labels.Text(EditorKeys.AnalysisBcNoteCc),
        EndConditionKind.SimplySupportedClamped => _labels.Text(EditorKeys.AnalysisBcNoteSc),
        _ => _labels.Text(EditorKeys.AnalysisBcNoteUnsupported)
    };

    public string LongitudinalTermsText
    {
        get => _longitudinalTermsText;
        set
        {
            if (SetProperty(ref _longitudinalTermsText, value ?? string.Empty))
            {
                Revalidate(notifyParent: true, changeReason: "Member longitudinal term set changed.");
            }
        }
    }

    public string RequestedModeCountText
    {
        get => _requestedModeCountText;
        set
        {
            if (SetProperty(ref _requestedModeCountText, value ?? string.Empty))
            {
                Revalidate(notifyParent: true, changeReason: "Requested mode count k changed.");
            }
        }
    }

    public bool IncludeClusterCompletion
    {
        get => _includeClusterCompletion;
        set
        {
            if (SetProperty(ref _includeClusterCompletion, value))
            {
                Revalidate(notifyParent: true, changeReason: "Cluster completion option changed.");
            }
        }
    }

    public string NormalizedResidualToleranceText
    {
        get => _normalizedResidualToleranceText;
        set
        {
            if (SetProperty(ref _normalizedResidualToleranceText, value ?? string.Empty))
            {
                Revalidate(notifyParent: true, changeReason: "Normalized residual tolerance changed.");
            }
        }
    }

    public string SymmetryToleranceText
    {
        get => _symmetryToleranceText;
        set
        {
            if (SetProperty(ref _symmetryToleranceText, value ?? string.Empty))
            {
                Revalidate(notifyParent: true, changeReason: "Symmetry tolerance changed.");
            }
        }
    }

    public string PositiveEigenvalueFloorText
    {
        get => _positiveEigenvalueFloorText;
        set
        {
            if (SetProperty(ref _positiveEigenvalueFloorText, value ?? string.Empty))
            {
                Revalidate(notifyParent: true, changeReason: "Positive eigenvalue floor changed.");
            }
        }
    }

    public SignatureSweepSpecification? ValidatedSignatureSweep => _validatedSignatureSweep;

    public MemberAnalysisSpecification? ValidatedMemberAnalysis => _validatedMemberAnalysis;

    public SolverPrecisionOptions? ValidatedPrecision => _validatedPrecision;

    public int ActiveTermCount => _selectedAnalysisType == AnalysisType.SignatureCurve
        ? 1
        : _validatedMemberAnalysis?.LongitudinalTerms.Count ?? 0;

    public bool IsValid =>
        _validatedPrecision is not null &&
        (_selectedAnalysisType == AnalysisType.SignatureCurve
            ? _validatedSignatureSweep is not null
            : _validatedMemberAnalysis is not null);

    public IReadOnlyList<Diagnostic> Diagnostics => _diagnostics;

    public string CanonicalAnalysisSummary
    {
        get
        {
            if (!IsValid)
            {
                return _labels.Text(EditorKeys.AnalysisCanonicalInvalid);
            }

            if (_selectedAnalysisType == AnalysisType.SignatureCurve && _validatedSignatureSweep is { } sig)
            {
                double minA = sig.HalfWavelengthsMm.Min();
                double maxA = sig.HalfWavelengthsMm.Max();
                return _labels.Format(
                    EditorKeys.AnalysisCanonicalSignature,
                    sig.HalfWavelengthsMm.Count,
                    minA.ToString("G12", CultureInfo.InvariantCulture),
                    maxA.ToString("G12", CultureInfo.InvariantCulture),
                    _validatedPrecision!.RequestedModeCount);
            }

            MemberAnalysisSpecification mem = _validatedMemberAnalysis!;
            return _labels.Format(
                EditorKeys.AnalysisCanonicalMember,
                mem.MemberLengthMm.ToString("G12", CultureInfo.InvariantCulture),
                mem.EndCondition switch
                {
                    EndConditionKind.SimplySupported => "S–S",
                    EndConditionKind.ClampedClamped => "C–C",
                    EndConditionKind.SimplySupportedClamped => "S–C",
                    _ => mem.EndCondition.ToString()
                },
                string.Join(", ", mem.LongitudinalTerms),
                _validatedPrecision!.RequestedModeCount);
        }
    }

    public void SetMemberLengthMm(double lengthMm)
    {
        UnitConverter.RequirePositiveFinite(lengthMm, nameof(lengthMm));
        _memberLengthText = EditorInputParsing.FormatNumber(EditorUnitConverter.FromCanonicalLengthMm(lengthMm, _memberLengthUnit));
        OnPropertyChanged(nameof(MemberLengthText));
        Revalidate(notifyParent: true, changeReason: $"Physical member length set to {lengthMm.ToString("G12", CultureInfo.InvariantCulture)} mm.");
    }

    /// <summary>
    /// Applies an explicit half-wavelength sequence (in canonical mm) and aligns the generator display fields
    /// to its endpoints and count without triggering an unapplied-generator warning.
    /// </summary>
    public void ApplyExplicitHalfWavelengthListMm(IReadOnlyList<double> halfWavelengthsMm, string? changeReason = null)
    {
        ArgumentNullException.ThrowIfNull(halfWavelengthsMm);
        if (halfWavelengthsMm.Count == 0)
        {
            throw new ArgumentException("At least one half-wavelength is required.", nameof(halfWavelengthsMm));
        }

        _halfWavelengthsText = string.Join(
            ", ",
            halfWavelengthsMm.Select(mm => EditorInputParsing.FormatNumber(EditorUnitConverter.FromCanonicalLengthMm(mm, _halfWavelengthUnit))));
        _logSweepMinText = EditorInputParsing.FormatNumber(EditorUnitConverter.FromCanonicalLengthMm(halfWavelengthsMm.Min(), _halfWavelengthUnit));
        _logSweepMaxText = EditorInputParsing.FormatNumber(EditorUnitConverter.FromCanonicalLengthMm(halfWavelengthsMm.Max(), _halfWavelengthUnit));
        _logSweepPointCountText = halfWavelengthsMm.Count.ToString(CultureInfo.InvariantCulture);
        _hasPendingLogSweepEdits = false;
        _logSweepErrorNotice = string.Empty;

        OnPropertyChanged(nameof(HalfWavelengthsText));
        OnPropertyChanged(nameof(LogSweepMinText));
        OnPropertyChanged(nameof(LogSweepMaxText));
        OnPropertyChanged(nameof(LogSweepPointCountText));
        Revalidate(notifyParent: true, changeReason: changeReason ?? "Signature Curve explicit half-wavelength list applied.");
        RaiseLogSweepStateProperties();
    }

    public void GenerateLogHalfWavelengths()
    {
        var errors = new List<Diagnostic>();
        var fieldErrors = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);

        bool minOk = EditorInputParsing.TryParsePositiveDouble(_logSweepMinText, "Log sweep a_min", HalfWavelengthUnitSymbol, out double rawMin, out Diagnostic? minErr);
        if (!minOk && minErr is not null) AddFieldError(fieldErrors, errors, nameof(LogSweepMinText), minErr);

        bool maxOk = EditorInputParsing.TryParsePositiveDouble(_logSweepMaxText, "Log sweep a_max", HalfWavelengthUnitSymbol, out double rawMax, out Diagnostic? maxErr);
        if (!maxOk && maxErr is not null) AddFieldError(fieldErrors, errors, nameof(LogSweepMaxText), maxErr);

        bool countOk = EditorInputParsing.TryParseIntInRange(_logSweepPointCountText, "Log sweep points", 2, 2000, out int count, out Diagnostic? countErr);
        if (!countOk && countErr is not null) AddFieldError(fieldErrors, errors, nameof(LogSweepPointCountText), countErr);

        if (minOk && maxOk && countOk)
        {
            double minMm = EditorUnitConverter.ToCanonicalLengthMm(rawMin, _halfWavelengthUnit);
            double maxMm = EditorUnitConverter.ToCanonicalLengthMm(rawMax, _halfWavelengthUnit);
            if (EditorInputParsing.TryGenerateLogHalfWavelengthsMm(minMm, maxMm, count, out IReadOnlyList<double> generatedMm, out Diagnostic? genErr))
            {
                _halfWavelengthsText = string.Join(
                    ", ",
                    generatedMm.Select(mm => EditorInputParsing.FormatNumber(EditorUnitConverter.FromCanonicalLengthMm(mm, _halfWavelengthUnit))));
                _hasPendingLogSweepEdits = false;
                _logSweepErrorNotice = string.Empty;
                OnPropertyChanged(nameof(HalfWavelengthsText));
                Revalidate(notifyParent: true, changeReason: $"Generated {count} log-spaced half-wavelengths.");
                RaiseLogSweepStateProperties();
                return;
            }

            if (genErr is not null)
            {
                AddFieldError(fieldErrors, errors, nameof(LogSweepMaxText), genErr);
            }
        }

        _diagnostics = Array.AsReadOnly(errors.ToArray());
        _logSweepErrorNotice = string.Join(" ", errors.Select(e => e.Reason));
        _hasPendingLogSweepEdits = !DoesLogSweepMatchActiveList;
        ReplaceErrors(fieldErrors);
        OnPropertyChanged(nameof(Diagnostics));
        RaiseLogSweepStateProperties();
    }

    /// <summary>
    /// Explicit helper mirroring upstream <c>analysis/msort.m</c> via
    /// <see cref="LongitudinalExpansionSpec.CanonicalizeLikeUpstreamMsort"/>:
    /// strips zeros, removes duplicates, and sorts ascending while strictly rejecting negative entries.
    /// </summary>
    public bool CanonicalizeLongitudinalTermsLikeMsort()
    {
        if (string.IsNullOrWhiteSpace(_longitudinalTermsText))
        {
            Revalidate(notifyParent: false, changeReason: null);
            return false;
        }

        string[] tokens = _longitudinalTermsText.Split([',', ';', ' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        var raw = new List<int>(tokens.Length);
        foreach (string token in tokens)
        {
            if (!int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
            {
                Revalidate(notifyParent: false, changeReason: null);
                return false;
            }

            raw.Add(parsed);
        }

        try
        {
            IReadOnlyList<int> canonical = LongitudinalExpansionSpec.CanonicalizeLikeUpstreamMsort(raw);
            _longitudinalTermsText = string.Join(", ", canonical);
            OnPropertyChanged(nameof(LongitudinalTermsText));
            Revalidate(notifyParent: true, changeReason: "Canonicalized longitudinal terms via msort order.");
            return true;
        }
        catch (ArgumentException)
        {
            Revalidate(notifyParent: false, changeReason: null);
            return false;
        }
    }

    /// <summary>
    /// Explicit guard verifying that half-wavelength mode cannot be paired with non-S-S boundaries or multi-term sets.
    /// </summary>
    public static Diagnostic? ValidateLengthModeSeparation(
        LengthParameterKind lengthKind,
        EndConditionKind endCondition,
        IReadOnlyList<int> longitudinalTerms)
    {
        if (lengthKind == LengthParameterKind.HalfWavelength &&
            (endCondition != EndConditionKind.SimplySupported ||
             longitudinalTerms.Count != 1 ||
             longitudinalTerms[0] != 1))
        {
            return Diagnostic.Create(
                EditorDiagnosticCodes.LengthSeparationViolation,
                DiagnosticSeverity.Error,
                AnalysisStage.InputValidation,
                "Half-wavelength analysis strictly requires EndConditionKind.SimplySupported and single term m = [1]. " +
                "Switch to GeneralBoundaryMember for physical member length L with C-C, S-C, or multiple terms.");
        }

        return null;
    }

    private void ConvertLengthField(
        ref string field,
        LengthDisplayUnit oldUnit,
        LengthDisplayUnit newUnit,
        string propertyName)
    {
        if (EditorInputParsing.TryParseFiniteDouble(field, propertyName, out double parsed, out _))
        {
            double canonicalMm = EditorUnitConverter.ToCanonicalLengthMm(parsed, oldUnit);
            field = EditorInputParsing.FormatNumber(EditorUnitConverter.FromCanonicalLengthMm(canonicalMm, newUnit));
            OnPropertyChanged(propertyName);
        }
    }

    private void OnLabelsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(HalfWavelengthSeparationNotice));
        OnPropertyChanged(nameof(HalfWavelengthMeaningNotice));
        OnPropertyChanged(nameof(SignedScanLimitNotice));
        OnPropertyChanged(nameof(ScanRangeBoundaryNotice));
        OnPropertyChanged(nameof(PhysicalMemberSeparationNotice));
        OnPropertyChanged(nameof(SignatureLockedEndConditionLabel));
        OnPropertyChanged(nameof(SignatureLockedTermsLabel));
        OnPropertyChanged(nameof(EndConditionOrientationNote));
        OnPropertyChanged(nameof(CanonicalAnalysisSummary));
        RaiseLogSweepStateProperties();
    }

    private void OnLogSweepSettingEdited()
    {
        _logSweepErrorNotice = string.Empty;
        _hasPendingLogSweepEdits = !DoesLogSweepMatchActiveList;
        RaiseLogSweepStateProperties();
    }

    private bool TryParseLogSweepParametersMm(out double minMm, out double maxMm, out int count)
    {
        minMm = 0.0;
        maxMm = 0.0;
        count = 0;

        if (!EditorInputParsing.TryParsePositiveDouble(_logSweepMinText, "Log sweep a_min", HalfWavelengthUnitSymbol, out double rawMin, out _) ||
            !EditorInputParsing.TryParsePositiveDouble(_logSweepMaxText, "Log sweep a_max", HalfWavelengthUnitSymbol, out double rawMax, out _) ||
            !EditorInputParsing.TryParseIntInRange(_logSweepPointCountText, "Log sweep points", 2, 2000, out int parsedCount, out _))
        {
            return false;
        }

        double canonicalMin = EditorUnitConverter.ToCanonicalLengthMm(rawMin, _halfWavelengthUnit);
        double canonicalMax = EditorUnitConverter.ToCanonicalLengthMm(rawMax, _halfWavelengthUnit);
        if (!double.IsFinite(canonicalMin) || !double.IsFinite(canonicalMax) || canonicalMin <= 0.0 || canonicalMax <= canonicalMin)
        {
            return false;
        }

        minMm = canonicalMin;
        maxMm = canonicalMax;
        count = parsedCount;
        return true;
    }

    private void RaiseLogSweepStateProperties()
    {
        OnPropertyChanged(nameof(DoesLogSweepMatchActiveList));
        OnPropertyChanged(nameof(HasUnappliedLogSweepSettings));
        OnPropertyChanged(nameof(UnappliedLogSweepNotice));
        OnPropertyChanged(nameof(HasLogSweepError));
        OnPropertyChanged(nameof(LogSweepErrorNotice));
        OnPropertyChanged(nameof(ActiveHalfWavelengthSummary));
        OnPropertyChanged(nameof(SignedScanLimitNotice));
        OnPropertyChanged(nameof(HasScanRangeBoundaryAlert));
        OnPropertyChanged(nameof(ScanRangeBoundaryNotice));
    }

    private void Revalidate(bool notifyParent, string? changeReason)
    {
        var diagnostics = new List<Diagnostic>();
        var fieldErrors = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);

        SignatureSweepSpecification? sigSpec = null;
        MemberAnalysisSpecification? memberSpec = null;

        if (_selectedAnalysisType == AnalysisType.SignatureCurve)
        {
            if (EditorInputParsing.TryParseHalfWavelengthListMm(_halfWavelengthsText, _halfWavelengthUnit, out IReadOnlyList<double> halfWavelengthsMm, out IReadOnlyList<Diagnostic> hwErrors))
            {
                sigSpec = new SignatureSweepSpecification(halfWavelengthsMm);
                // Cross-check with Task F longitudinal expansion guard on boundary endpoints.
                _ = LongitudinalExpansionSpec.FromSignatureSweep(sigSpec, 0);
            }
            else
            {
                foreach (Diagnostic err in hwErrors)
                {
                    AddFieldError(fieldErrors, diagnostics, nameof(HalfWavelengthsText), err);
                }
            }
        }
        else
        {
            double memberLengthMm = 0.0;
            bool lengthOk = EditorInputParsing.TryParsePositiveDouble(_memberLengthText, "Physical Member Length L", MemberLengthUnitSymbol, out double rawLen, out Diagnostic? lenErr);
            if (!lengthOk && lenErr is not null)
            {
                AddFieldError(fieldErrors, diagnostics, nameof(MemberLengthText), lenErr);
            }
            else if (lengthOk)
            {
                memberLengthMm = EditorUnitConverter.ToCanonicalLengthMm(rawLen, _memberLengthUnit);
                if (!double.IsFinite(memberLengthMm) || memberLengthMm <= 0.0)
                {
                    lengthOk = false;
                    AddFieldError(fieldErrors, diagnostics, nameof(MemberLengthText), EditorDiagnosticCodes.OutOfRangeValue, "Physical member length L overflows canonical mm range.");
                }
            }

            bool termsOk = EditorInputParsing.TryParseStrictLongitudinalTerms(_longitudinalTermsText, out IReadOnlyList<int> terms, out IReadOnlyList<Diagnostic> termErrors);
            if (!termsOk)
            {
                foreach (Diagnostic err in termErrors)
                {
                    AddFieldError(fieldErrors, diagnostics, nameof(LongitudinalTermsText), err);
                }
            }

            if (lengthOk && termsOk)
            {
                memberSpec = new MemberAnalysisSpecification(memberLengthMm, _memberEndCondition, terms);
                _ = LongitudinalExpansionSpec.FromMemberAnalysis(memberSpec);
            }
        }

        // Precision options
        bool kOk = EditorInputParsing.TryParseIntInRange(_requestedModeCountText, "Requested mode count k", 1, 200, out int k, out Diagnostic? kErr);
        if (!kOk && kErr is not null) AddFieldError(fieldErrors, diagnostics, nameof(RequestedModeCountText), kErr);

        bool resOk = EditorInputParsing.TryParsePositiveDouble(_normalizedResidualToleranceText, "Normalized residual tolerance", CanonicalUnits.Dimensionless, out double resTol, out Diagnostic? resErr);
        if (!resOk && resErr is not null) AddFieldError(fieldErrors, diagnostics, nameof(NormalizedResidualToleranceText), resErr);

        bool symOk = EditorInputParsing.TryParsePositiveDouble(_symmetryToleranceText, "Symmetry tolerance", CanonicalUnits.Dimensionless, out double symTol, out Diagnostic? symErr);
        if (!symOk && symErr is not null) AddFieldError(fieldErrors, diagnostics, nameof(SymmetryToleranceText), symErr);

        bool floorOk = EditorInputParsing.TryParsePositiveDouble(_positiveEigenvalueFloorText, "Positive eigenvalue floor", CanonicalUnits.Dimensionless, out double eigFloor, out Diagnostic? floorErr);
        if (!floorOk && floorErr is not null) AddFieldError(fieldErrors, diagnostics, nameof(PositiveEigenvalueFloorText), floorErr);

        SolverPrecisionOptions? precision = null;
        if (kOk && resOk && symOk && floorOk)
        {
            precision = new SolverPrecisionOptions(
                requestedModeCount: k,
                includeClusterCompletion: _includeClusterCompletion,
                normalizedResidualTolerance: resTol,
                symmetryTolerance: symTol,
                positiveEigenvalueFloor: eigFloor);
        }

        _validatedSignatureSweep = sigSpec;
        _validatedMemberAnalysis = memberSpec;
        _validatedPrecision = precision;
        _diagnostics = Array.AsReadOnly(diagnostics.ToArray());
        ReplaceErrors(fieldErrors);

        OnPropertyChanged(nameof(ValidatedSignatureSweep));
        OnPropertyChanged(nameof(ValidatedMemberAnalysis));
        OnPropertyChanged(nameof(ValidatedPrecision));
        OnPropertyChanged(nameof(ActiveTermCount));
        OnPropertyChanged(nameof(IsValid));
        OnPropertyChanged(nameof(Diagnostics));
        OnPropertyChanged(nameof(CanonicalAnalysisSummary));
        RaiseLogSweepStateProperties();

        if (notifyParent && !_suppressChangeNotification)
        {
            InputChanged?.Invoke(this, changeReason ?? string.Empty);
        }
    }

    private static void AddFieldError(
        Dictionary<string, IReadOnlyList<string>> fieldErrors,
        List<Diagnostic> diagnostics,
        string propertyName,
        string code,
        string reason)
    {
        AddFieldError(
            fieldErrors,
            diagnostics,
            propertyName,
            Diagnostic.Create(code, DiagnosticSeverity.Error, AnalysisStage.InputValidation, reason));
    }

    private static void AddFieldError(
        Dictionary<string, IReadOnlyList<string>> fieldErrors,
        List<Diagnostic> diagnostics,
        string propertyName,
        Diagnostic diagnostic)
    {
        diagnostics.Add(diagnostic);
        if (fieldErrors.TryGetValue(propertyName, out IReadOnlyList<string>? existing))
        {
            fieldErrors[propertyName] = [.. existing, diagnostic.Reason];
        }
        else
        {
            fieldErrors[propertyName] = [diagnostic.Reason];
        }
    }
}
