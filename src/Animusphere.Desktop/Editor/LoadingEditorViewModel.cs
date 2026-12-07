using System.Collections.ObjectModel;
using System.Globalization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;

namespace Animusphere.Desktop.Editor;

/// <summary>
/// Editable row representing one node's longitudinal reference stress in MPa (compression positive).
/// </summary>
public sealed class NodalStressRowViewModel : ObservableEditorObject
{
    private readonly Action<int> _onStressChanged;
    private string _stressMpaText;

    public NodalStressRowViewModel(int nodeId, double xMm, double zMm, double initialStressMpa, Action<int> onStressChanged)
    {
        ArgumentNullException.ThrowIfNull(onStressChanged);
        NodeId = nodeId;
        XMm = xMm;
        ZMm = zMm;
        _stressMpaText = EditorInputParsing.FormatNumber(initialStressMpa);
        _onStressChanged = onStressChanged;
    }

    public int NodeId { get; }

    public double XMm { get; }

    public double ZMm { get; }

    public string CoordinatesDisplay =>
        $"({XMm.ToString("F2", CultureInfo.InvariantCulture)}, {ZMm.ToString("F2", CultureInfo.InvariantCulture)}) mm";

    public string StressMpaText
    {
        get => _stressMpaText;
        set
        {
            if (SetProperty(ref _stressMpaText, value ?? string.Empty))
            {
                _onStressChanged(NodeId);
            }
        }
    }

    public void SetStressSilently(double stressMpa)
    {
        string formatted = EditorInputParsing.FormatNumber(stressMpa);
        if (!string.Equals(_stressMpaText, formatted, StringComparison.Ordinal))
        {
            _stressMpaText = formatted;
            OnPropertyChanged(nameof(StressMpaText));
        }
    }
}

/// <summary>
/// Editor ViewModel for mutually exclusive reference loading inputs:
/// (1) Centroidal geometric-axis resultants (N, Mx, Mz), OR
/// (2) Explicit per-node longitudinal stresses (MPa).
/// Locks principal-axis moments (M11/M22) pending A-01 verification.
/// </summary>
public sealed class LoadingEditorViewModel : ObservableEditorObject
{
    private static readonly IReadOnlyList<LoadingInputKind> SupportedLoadingKinds = Array.AsReadOnly([
        LoadingInputKind.CentroidalResultants,
        LoadingInputKind.NodalLongitudinalStress
    ]);

    private static readonly IReadOnlyList<ForceDisplayUnit> SupportedForceUnits = Array.AsReadOnly([
        ForceDisplayUnit.Kilonewton,
        ForceDisplayUnit.Newton
    ]);

    private static readonly IReadOnlyList<MomentDisplayUnit> SupportedMomentUnits = Array.AsReadOnly([
        MomentDisplayUnit.KilonewtonMeter,
        MomentDisplayUnit.NewtonMillimeter
    ]);

    private readonly EditorLabels _labels;
    private string _loadingId = "load-pure-bending-mx1";
    private string _source = "ADR06 default pure bending +Mx = 1 kN*m";
    private LoadingInputKind _selectedLoadingKind = LoadingInputKind.CentroidalResultants;
    private ForceDisplayUnit _forceUnit = ForceDisplayUnit.Kilonewton;
    private MomentDisplayUnit _momentUnit = MomentDisplayUnit.KilonewtonMeter;
    private string _axialForceText = "0";
    private string _momentXText = "1";
    private string _momentZText = "0";
    private string _uniformStressFillText = "1";

    private SectionMesh? _currentMesh;
    private LoadingDefinition? _validatedLoading;
    private IReadOnlyList<Diagnostic> _diagnostics = [];
    private Diagnostic? _a01AttemptDiagnostic;
    private bool _suppressChangeNotification;

    public LoadingEditorViewModel(EditorLabels? labels = null)
    {
        _labels = labels ?? new EditorLabels();
        _labels.PropertyChanged += OnLabelsChanged;
        ApplyAdr06PureBendingCommand = new EditorRelayCommand(ApplyAdr06PureBendingPreset);
        ApplyUniformCompressionCommand = new EditorRelayCommand(ApplyUniformNodalStressFromField);
        Revalidate(notifyParent: false, changeReason: null);
    }

    public event EventHandler<string>? InputChanged;

    public IReadOnlyList<LoadingInputKind> AvailableLoadingKinds => SupportedLoadingKinds;

    public IReadOnlyList<ForceDisplayUnit> AvailableForceUnits => SupportedForceUnits;

    public IReadOnlyList<MomentDisplayUnit> AvailableMomentUnits => SupportedMomentUnits;

    public ObservableCollection<NodalStressRowViewModel> NodalStressRows { get; } = [];

    public EditorRelayCommand ApplyAdr06PureBendingCommand { get; }

    public EditorRelayCommand ApplyUniformCompressionCommand { get; }

    public bool IsPrincipalAxisLocked => EditorDiagnosticCodes.IsPrincipalAxisLocked;

    public string A01LockNotice => _labels.Text(EditorKeys.NoticeA01Lock);

    public string SignConventionNotice => _labels.Text(EditorKeys.NoticeSignConvention);

    public MomentAxisConvention ActiveMomentAxisConvention => MomentAxisConvention.CentroidalGeometricAxes;

    public string LoadingId
    {
        get => _loadingId;
        set
        {
            if (SetProperty(ref _loadingId, value ?? string.Empty))
            {
                Revalidate(notifyParent: true, changeReason: "Loading ID changed.");
            }
        }
    }

    public string Source
    {
        get => _source;
        set
        {
            if (SetProperty(ref _source, value ?? string.Empty))
            {
                Revalidate(notifyParent: true, changeReason: "Loading source note changed.");
            }
        }
    }

    public LoadingInputKind SelectedLoadingKind
    {
        get => _selectedLoadingKind;
        set
        {
            if (SetProperty(ref _selectedLoadingKind, value))
            {
                OnPropertyChanged(nameof(IsCentroidalMode));
                OnPropertyChanged(nameof(IsNodalStressMode));
                Revalidate(notifyParent: true, changeReason: $"Loading mode switched to {value}.");
            }
        }
    }

    public bool IsCentroidalMode => _selectedLoadingKind == LoadingInputKind.CentroidalResultants;

    public bool IsNodalStressMode => _selectedLoadingKind == LoadingInputKind.NodalLongitudinalStress;

    public ForceDisplayUnit ForceUnit
    {
        get => _forceUnit;
        set
        {
            if (_forceUnit == value)
            {
                return;
            }

            ForceDisplayUnit previous = _forceUnit;
            _forceUnit = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ForceUnitSymbol));

            _suppressChangeNotification = true;
            try
            {
                if (EditorInputParsing.TryParseFiniteDouble(_axialForceText, "N", out double parsed, out _))
                {
                    double canonicalN = EditorUnitConverter.ToCanonicalForceN(parsed, previous);
                    _axialForceText = EditorInputParsing.FormatNumber(EditorUnitConverter.FromCanonicalForceN(canonicalN, value));
                    OnPropertyChanged(nameof(AxialForceText));
                }
            }
            finally
            {
                _suppressChangeNotification = false;
            }

            Revalidate(notifyParent: true, changeReason: null);
        }
    }

    public string ForceUnitSymbol => EditorUnitConverter.GetSymbol(_forceUnit);

    public MomentDisplayUnit MomentUnit
    {
        get => _momentUnit;
        set
        {
            if (_momentUnit == value)
            {
                return;
            }

            MomentDisplayUnit previous = _momentUnit;
            _momentUnit = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(MomentUnitSymbol));

            _suppressChangeNotification = true;
            try
            {
                if (EditorInputParsing.TryParseFiniteDouble(_momentXText, "Mx", out double parsedMx, out _))
                {
                    double canonicalMx = EditorUnitConverter.ToCanonicalMomentNmm(parsedMx, previous);
                    _momentXText = EditorInputParsing.FormatNumber(EditorUnitConverter.FromCanonicalMomentNmm(canonicalMx, value));
                    OnPropertyChanged(nameof(MomentXText));
                }

                if (EditorInputParsing.TryParseFiniteDouble(_momentZText, "Mz", out double parsedMz, out _))
                {
                    double canonicalMz = EditorUnitConverter.ToCanonicalMomentNmm(parsedMz, previous);
                    _momentZText = EditorInputParsing.FormatNumber(EditorUnitConverter.FromCanonicalMomentNmm(canonicalMz, value));
                    OnPropertyChanged(nameof(MomentZText));
                }
            }
            finally
            {
                _suppressChangeNotification = false;
            }

            Revalidate(notifyParent: true, changeReason: null);
        }
    }

    public string MomentUnitSymbol => EditorUnitConverter.GetSymbol(_momentUnit);

    public string AxialForceText
    {
        get => _axialForceText;
        set
        {
            if (SetProperty(ref _axialForceText, value ?? string.Empty))
            {
                Revalidate(notifyParent: true, changeReason: "Reference axial force N changed.");
            }
        }
    }

    public string MomentXText
    {
        get => _momentXText;
        set
        {
            if (SetProperty(ref _momentXText, value ?? string.Empty))
            {
                Revalidate(notifyParent: true, changeReason: "Reference moment Mx changed.");
            }
        }
    }

    public string MomentZText
    {
        get => _momentZText;
        set
        {
            if (SetProperty(ref _momentZText, value ?? string.Empty))
            {
                Revalidate(notifyParent: true, changeReason: "Reference moment Mz changed.");
            }
        }
    }

    public string UniformStressFillText
    {
        get => _uniformStressFillText;
        set => SetProperty(ref _uniformStressFillText, value ?? string.Empty);
    }

    public LoadingDefinition? ValidatedLoading => _validatedLoading;

    public bool IsValid => _validatedLoading is not null;

    public IReadOnlyList<Diagnostic> Diagnostics => _diagnostics;

    public string CanonicalLoadingSummary
    {
        get
        {
            if (_validatedLoading is null)
            {
                return _labels.Text(EditorKeys.LoadingCanonicalInvalid);
            }

            if (_validatedLoading.CentroidalLoading is { } c)
            {
                return _labels.Format(
                    EditorKeys.LoadingCanonicalCentroidal,
                    c.AxisConvention,
                    c.AxialForceN.ToString("G12", CultureInfo.InvariantCulture),
                    c.MomentXMxNmm.ToString("G12", CultureInfo.InvariantCulture),
                    c.MomentZMzNmm.ToString("G12", CultureInfo.InvariantCulture));
            }

            IReadOnlyList<NodalStressEntry> entries = _validatedLoading.NodalStresses ?? [];
            double minStress = entries.Min(e => e.LongitudinalStressMpa);
            double maxStress = entries.Max(e => e.LongitudinalStressMpa);
            return _labels.Format(
                EditorKeys.LoadingCanonicalNodal,
                entries.Count,
                minStress.ToString("G12", CultureInfo.InvariantCulture),
                maxStress.ToString("G12", CultureInfo.InvariantCulture));
        }
    }

    /// <summary>
    /// Explicitly rejects any attempt to select PrincipalAxes (M11/M22) while A-01 remains unverified.
    /// </summary>
    public bool TrySelectMomentAxisConvention(MomentAxisConvention requestedConvention, out Diagnostic? rejectionDiagnostic)
    {
        if (requestedConvention == MomentAxisConvention.CentroidalGeometricAxes)
        {
            _a01AttemptDiagnostic = null;
            rejectionDiagnostic = null;
            Revalidate(notifyParent: false, changeReason: null);
            return true;
        }

        rejectionDiagnostic = Diagnostic.Create(
            EditorDiagnosticCodes.PrincipalAxesLockedA01,
            DiagnosticSeverity.Error,
            AnalysisStage.InputValidation,
            A01LockNotice);
        _a01AttemptDiagnostic = rejectionDiagnostic;
        Revalidate(notifyParent: false, changeReason: null);
        return false;
    }

    public void ClearPrincipalAxisAttemptNotice()
    {
        if (_a01AttemptDiagnostic is not null)
        {
            _a01AttemptDiagnostic = null;
            Revalidate(notifyParent: false, changeReason: null);
        }
    }

    /// <summary>
    /// Synchronizes per-node stress rows with the active section mesh while preserving existing
    /// stress values for unchanged node IDs (defaulting new nodes to uniform 1 MPa compression).
    /// </summary>
    public void SyncWithMesh(SectionMesh? mesh)
    {
        _currentMesh = mesh;
        var previousValues = new Dictionary<int, string>(NodalStressRows.Count);
        foreach (NodalStressRowViewModel row in NodalStressRows)
        {
            previousValues[row.NodeId] = row.StressMpaText;
        }

        NodalStressRows.Clear();
        if (mesh is not null)
        {
            double defaultStress = EditorInputParsing.TryParseFiniteDouble(_uniformStressFillText, "Uniform stress", out double parsedFill, out _)
                ? parsedFill
                : 1.0;

            foreach (SectionNode node in mesh.Nodes)
            {
                var row = new NodalStressRowViewModel(node.Id, node.XMm, node.ZMm, defaultStress, OnNodalStressRowChanged);
                if (previousValues.TryGetValue(node.Id, out string? existingText))
                {
                    row.StressMpaText = existingText;
                }

                NodalStressRows.Add(row);
            }
        }

        Revalidate(notifyParent: false, changeReason: null);
    }

    public void ApplyAdr06PureBendingPreset()
    {
        _suppressChangeNotification = true;
        try
        {
            _selectedLoadingKind = LoadingInputKind.CentroidalResultants;
            _loadingId = "load-pure-bending-mx1";
            _source = "ADR06 default pure bending +Mx = 1 kN*m";
            _axialForceText = "0";
            _momentXText = EditorInputParsing.FormatNumber(EditorUnitConverter.FromCanonicalMomentNmm(1_000_000.0, _momentUnit));
            _momentZText = "0";
            _a01AttemptDiagnostic = null;

            OnPropertyChanged(nameof(SelectedLoadingKind));
            OnPropertyChanged(nameof(IsCentroidalMode));
            OnPropertyChanged(nameof(IsNodalStressMode));
            OnPropertyChanged(nameof(LoadingId));
            OnPropertyChanged(nameof(Source));
            OnPropertyChanged(nameof(AxialForceText));
            OnPropertyChanged(nameof(MomentXText));
            OnPropertyChanged(nameof(MomentZText));
        }
        finally
        {
            _suppressChangeNotification = false;
        }

        Revalidate(notifyParent: true, changeReason: "Applied ADR06 pure bending (+Mx = 1 kN*m) reference load.");
    }

    public void ApplyUniformNodalStress(double stressMpa)
    {
        UnitConverter.RequireFinite(stressMpa, nameof(stressMpa));
        _suppressChangeNotification = true;
        try
        {
            _selectedLoadingKind = LoadingInputKind.NodalLongitudinalStress;
            _loadingId = $"load-uniform-stress-{stressMpa.ToString("G6", CultureInfo.InvariantCulture)}mpa";
            _source = $"Uniform nodal longitudinal stress = {stressMpa.ToString("G12", CultureInfo.InvariantCulture)} MPa";
            _uniformStressFillText = EditorInputParsing.FormatNumber(stressMpa);
            foreach (NodalStressRowViewModel row in NodalStressRows)
            {
                row.SetStressSilently(stressMpa);
            }

            OnPropertyChanged(nameof(SelectedLoadingKind));
            OnPropertyChanged(nameof(IsCentroidalMode));
            OnPropertyChanged(nameof(IsNodalStressMode));
            OnPropertyChanged(nameof(LoadingId));
            OnPropertyChanged(nameof(Source));
            OnPropertyChanged(nameof(UniformStressFillText));
        }
        finally
        {
            _suppressChangeNotification = false;
        }

        Revalidate(notifyParent: true, changeReason: $"Applied uniform nodal stress ({stressMpa.ToString("G12", CultureInfo.InvariantCulture)} MPa).");
    }

    private void ApplyUniformNodalStressFromField()
    {
        if (!EditorInputParsing.TryParseFiniteDouble(_uniformStressFillText, "Uniform nodal stress", out double stressMpa, out Diagnostic? error))
        {
            if (error is not null)
            {
                _diagnostics = [error];
                ReplaceErrors(new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
                {
                    [nameof(UniformStressFillText)] = [error.Reason]
                });
                OnPropertyChanged(nameof(Diagnostics));
            }

            return;
        }

        ApplyUniformNodalStress(stressMpa);
    }

    private void OnNodalStressRowChanged(int nodeId)
    {
        if (_suppressChangeNotification)
        {
            return;
        }

        Revalidate(notifyParent: true, changeReason: $"Nodal longitudinal stress changed at node {nodeId}.");
    }

    private void OnLabelsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(A01LockNotice));
        OnPropertyChanged(nameof(SignConventionNotice));
        OnPropertyChanged(nameof(CanonicalLoadingSummary));
    }

    private void Revalidate(bool notifyParent, string? changeReason)
    {
        var diagnostics = new List<Diagnostic>();
        var fieldErrors = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);

        if (_a01AttemptDiagnostic is not null)
        {
            diagnostics.Add(_a01AttemptDiagnostic);
        }

        if (string.IsNullOrWhiteSpace(_loadingId))
        {
            AddFieldError(fieldErrors, diagnostics, nameof(LoadingId), EditorDiagnosticCodes.InputRequired, "Loading ID must be non-empty.");
        }

        if (string.IsNullOrWhiteSpace(_source))
        {
            AddFieldError(fieldErrors, diagnostics, nameof(Source), EditorDiagnosticCodes.InputRequired, "Loading source note must be non-empty.");
        }

        LoadingDefinition? built = null;
        if (_selectedLoadingKind == LoadingInputKind.CentroidalResultants)
        {
            bool nOk = EditorInputParsing.TryParseFiniteDouble(_axialForceText, "Axial Force N", out double rawN, out Diagnostic? nErr);
            if (!nOk && nErr is not null) AddFieldError(fieldErrors, diagnostics, nameof(AxialForceText), nErr);

            bool mxOk = EditorInputParsing.TryParseFiniteDouble(_momentXText, "Moment Mx", out double rawMx, out Diagnostic? mxErr);
            if (!mxOk && mxErr is not null) AddFieldError(fieldErrors, diagnostics, nameof(MomentXText), mxErr);

            bool mzOk = EditorInputParsing.TryParseFiniteDouble(_momentZText, "Moment Mz", out double rawMz, out Diagnostic? mzErr);
            if (!mzOk && mzErr is not null) AddFieldError(fieldErrors, diagnostics, nameof(MomentZText), mzErr);

            if (nOk && mxOk && mzOk)
            {
                double canonicalN = EditorUnitConverter.ToCanonicalForceN(rawN, _forceUnit);
                double canonicalMx = EditorUnitConverter.ToCanonicalMomentNmm(rawMx, _momentUnit);
                double canonicalMz = EditorUnitConverter.ToCanonicalMomentNmm(rawMz, _momentUnit);

                if (!double.IsFinite(canonicalN))
                {
                    AddFieldError(fieldErrors, diagnostics, nameof(AxialForceText), EditorDiagnosticCodes.OutOfRangeValue, "Axial force N overflows canonical N range.");
                }

                if (!double.IsFinite(canonicalMx))
                {
                    AddFieldError(fieldErrors, diagnostics, nameof(MomentXText), EditorDiagnosticCodes.OutOfRangeValue, "Moment Mx overflows canonical N*mm range.");
                }

                if (!double.IsFinite(canonicalMz))
                {
                    AddFieldError(fieldErrors, diagnostics, nameof(MomentZText), EditorDiagnosticCodes.OutOfRangeValue, "Moment Mz overflows canonical N*mm range.");
                }

                if (canonicalN == 0.0 && canonicalMx == 0.0 && canonicalMz == 0.0)
                {
                    diagnostics.Add(Diagnostic.Create(
                        EditorDiagnosticCodes.ZeroReferenceLoadingWarning,
                        DiagnosticSeverity.Warning,
                        AnalysisStage.InputValidation,
                        "All centroidal reference loads (N, Mx, Mz) are zero; elastic buckling requires a non-zero reference stress state."));
                }

                if (!diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error))
                {
                    built = LoadingDefinition.FromCentroidalResultants(
                        id: _loadingId.Trim(),
                        centroidalLoading: new CentroidalLoadingInput(
                            axialForceN: canonicalN,
                            momentXMxNmm: canonicalMx,
                            momentZMzNmm: canonicalMz,
                            axisConvention: MomentAxisConvention.CentroidalGeometricAxes),
                        source: _source.Trim());
                }
            }
        }
        else
        {
            if (_currentMesh is null)
            {
                diagnostics.Add(Diagnostic.Create(
                    EditorDiagnosticCodes.NodalStressIncomplete,
                    DiagnosticSeverity.Error,
                    AnalysisStage.InputValidation,
                    "A valid section mesh is required before nodal longitudinal stresses can be validated."));
            }
            else if (NodalStressRows.Count != _currentMesh.Nodes.Count)
            {
                diagnostics.Add(Diagnostic.Create(
                    EditorDiagnosticCodes.NodalStressIncomplete,
                    DiagnosticSeverity.Error,
                    AnalysisStage.InputValidation,
                    $"Nodal stress table has {NodalStressRows.Count} rows, but active mesh requires exactly {_currentMesh.Nodes.Count} nodes."));
            }
            else
            {
                var entries = new List<NodalStressEntry>(NodalStressRows.Count);
                var seenIds = new HashSet<int>();
                bool anyNonZero = false;

                foreach (NodalStressRowViewModel row in NodalStressRows)
                {
                    if (!seenIds.Add(row.NodeId))
                    {
                        diagnostics.Add(Diagnostic.Create(
                            EditorDiagnosticCodes.NodalStressDuplicateNode,
                            DiagnosticSeverity.Error,
                            AnalysisStage.InputValidation,
                            $"Duplicate nodal stress entry for node ID {row.NodeId}.",
                            entityId: row.NodeId.ToString(CultureInfo.InvariantCulture)));
                        continue;
                    }

                    if (!_currentMesh.ExternalNodeIdToIndex.ContainsKey(row.NodeId))
                    {
                        diagnostics.Add(Diagnostic.Create(
                            EditorDiagnosticCodes.NodalStressIncomplete,
                            DiagnosticSeverity.Error,
                            AnalysisStage.InputValidation,
                            $"Nodal stress entry references unknown node ID {row.NodeId}.",
                            entityId: row.NodeId.ToString(CultureInfo.InvariantCulture)));
                        continue;
                    }

                    if (!EditorInputParsing.TryParseFiniteDouble(row.StressMpaText, $"Node {row.NodeId} stress σ", out double stressMpa, out Diagnostic? stressErr))
                    {
                        if (stressErr is not null)
                        {
                            diagnostics.Add(stressErr with { EntityId = row.NodeId.ToString(CultureInfo.InvariantCulture) });
                        }

                        continue;
                    }

                    if (stressMpa != 0.0)
                    {
                        anyNonZero = true;
                    }

                    entries.Add(new NodalStressEntry(row.NodeId, stressMpa));
                }

                if (!anyNonZero && entries.Count == _currentMesh.Nodes.Count)
                {
                    diagnostics.Add(Diagnostic.Create(
                        EditorDiagnosticCodes.ZeroReferenceLoadingWarning,
                        DiagnosticSeverity.Warning,
                        AnalysisStage.InputValidation,
                        "All nodal longitudinal stresses are zero; elastic buckling requires a non-zero reference stress state."));
                }

                if (!diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error))
                {
                    built = LoadingDefinition.FromNodalStresses(
                        id: _loadingId.Trim(),
                        nodalStresses: entries,
                        source: _source.Trim());
                }
            }
        }

        _validatedLoading = built;
        _diagnostics = Array.AsReadOnly(diagnostics.ToArray());
        ReplaceErrors(fieldErrors);

        OnPropertyChanged(nameof(ValidatedLoading));
        OnPropertyChanged(nameof(IsValid));
        OnPropertyChanged(nameof(Diagnostics));
        OnPropertyChanged(nameof(CanonicalLoadingSummary));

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
