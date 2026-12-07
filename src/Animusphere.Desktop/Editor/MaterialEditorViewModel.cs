using System.Globalization;
using Animusphere.Cufsm.Engineering;

namespace Animusphere.Desktop.Editor;

/// <summary>
/// Editor ViewModel for homogeneous isotropic linear-elastic steel material parameters.
/// Default steel: E = 210000 MPa, nu = 0.3, derived G = E / (2 * (1 + nu)).
/// Orthotropic and multi-material models remain locked until independently verified.
/// </summary>
public sealed class MaterialEditorViewModel : ObservableEditorObject
{
    private static readonly IReadOnlyList<ModulusDisplayUnit> SupportedModulusUnits =
        Array.AsReadOnly([ModulusDisplayUnit.Megapascal, ModulusDisplayUnit.Gigapascal]);

    private readonly EditorLabels _labels;
    private string _materialId = "steel-default";
    private string _materialName = "Default Isotropic Steel";
    private string _source = "Animusphere canonical default steel (E = 210000 MPa, nu = 0.3)";
    private ModulusDisplayUnit _modulusUnit = ModulusDisplayUnit.Megapascal;
    private string _youngsModulusText = EditorInputParsing.FormatNumber(ContractMetadata.DefaultSteelYoungsModulusMpa);
    private string _poissonsRatioText = EditorInputParsing.FormatNumber(ContractMetadata.DefaultSteelPoissonsRatio);
    private bool _useExplicitShearModulus;
    private string _explicitShearModulusText = string.Empty;
    private MaterialDefinition? _validatedMaterial;
    private IReadOnlyList<Diagnostic> _diagnostics = [];
    private bool _suppressChangeNotification;

    public MaterialEditorViewModel(EditorLabels? labels = null)
    {
        _labels = labels ?? new EditorLabels();
        _labels.PropertyChanged += OnLabelsChanged;
        ResetDefaultSteelCommand = new EditorRelayCommand(ResetToDefaultSteel);
        Revalidate(notifyParent: false, changeReason: null);
    }

    public event EventHandler<string>? InputChanged;

    public IReadOnlyList<ModulusDisplayUnit> AvailableModulusUnits => SupportedModulusUnits;

    public EditorRelayCommand ResetDefaultSteelCommand { get; }

    public string LockedMaterialModelNotice => _labels.Text(EditorKeys.NoticeMaterialModel);

    public MaterialModel ActiveMaterialModel => MaterialModel.IsotropicLinearElastic;

    public bool IsOrthotropicModelLocked => true;

    public string MaterialId
    {
        get => _materialId;
        set
        {
            if (SetProperty(ref _materialId, value ?? string.Empty))
            {
                Revalidate(notifyParent: true, changeReason: "Material ID changed.");
            }
        }
    }

    public string MaterialName
    {
        get => _materialName;
        set
        {
            if (SetProperty(ref _materialName, value ?? string.Empty))
            {
                Revalidate(notifyParent: true, changeReason: "Material name changed.");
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
                Revalidate(notifyParent: true, changeReason: "Material source note changed.");
            }
        }
    }

    public ModulusDisplayUnit ModulusUnit
    {
        get => _modulusUnit;
        set
        {
            if (_modulusUnit == value)
            {
                return;
            }

            ModulusDisplayUnit previousUnit = _modulusUnit;
            _modulusUnit = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ModulusUnitSymbol));

            // Convert displayed values cleanly without altering canonical physical quantities.
            _suppressChangeNotification = true;
            try
            {
                if (EditorInputParsing.TryParseFiniteDouble(_youngsModulusText, "E", out double oldE, out _))
                {
                    double canonicalE = EditorUnitConverter.ToCanonicalModulusMpa(oldE, previousUnit);
                    _youngsModulusText = EditorInputParsing.FormatNumber(
                        EditorUnitConverter.FromCanonicalModulusMpa(canonicalE, value));
                    OnPropertyChanged(nameof(YoungsModulusText));
                }

                if (_useExplicitShearModulus &&
                    EditorInputParsing.TryParseFiniteDouble(_explicitShearModulusText, "G", out double oldG, out _))
                {
                    double canonicalG = EditorUnitConverter.ToCanonicalModulusMpa(oldG, previousUnit);
                    _explicitShearModulusText = EditorInputParsing.FormatNumber(
                        EditorUnitConverter.FromCanonicalModulusMpa(canonicalG, value));
                    OnPropertyChanged(nameof(ExplicitShearModulusText));
                }
            }
            finally
            {
                _suppressChangeNotification = false;
            }

            Revalidate(notifyParent: true, changeReason: null);
        }
    }

    public string ModulusUnitSymbol => EditorUnitConverter.GetSymbol(_modulusUnit);

    public string YoungsModulusText
    {
        get => _youngsModulusText;
        set
        {
            if (SetProperty(ref _youngsModulusText, value ?? string.Empty))
            {
                Revalidate(notifyParent: true, changeReason: "Young's modulus E changed.");
            }
        }
    }

    public string PoissonsRatioText
    {
        get => _poissonsRatioText;
        set
        {
            if (SetProperty(ref _poissonsRatioText, value ?? string.Empty))
            {
                Revalidate(notifyParent: true, changeReason: "Poisson's ratio nu changed.");
            }
        }
    }

    public bool UseExplicitShearModulus
    {
        get => _useExplicitShearModulus;
        set
        {
            if (SetProperty(ref _useExplicitShearModulus, value))
            {
                if (value && string.IsNullOrWhiteSpace(_explicitShearModulusText) && _validatedMaterial is not null)
                {
                    _explicitShearModulusText = EditorInputParsing.FormatNumber(
                        EditorUnitConverter.FromCanonicalModulusMpa(_validatedMaterial.ShearModulusMpa, _modulusUnit));
                    OnPropertyChanged(nameof(ExplicitShearModulusText));
                }

                Revalidate(notifyParent: true, changeReason: "Shear modulus derivation mode changed.");
            }
        }
    }

    public string ExplicitShearModulusText
    {
        get => _explicitShearModulusText;
        set
        {
            if (SetProperty(ref _explicitShearModulusText, value ?? string.Empty))
            {
                Revalidate(notifyParent: true, changeReason: "Explicit shear modulus G changed.");
            }
        }
    }

    public MaterialDefinition? ValidatedMaterial => _validatedMaterial;

    public bool IsValid => _validatedMaterial is not null;

    public IReadOnlyList<Diagnostic> Diagnostics => _diagnostics;

    public string DerivedShearModulusSummary
    {
        get
        {
            if (_validatedMaterial is null)
            {
                return _labels.Text(EditorKeys.MaterialGUnavailable);
            }

            double displayG = EditorUnitConverter.FromCanonicalModulusMpa(_validatedMaterial.ShearModulusMpa, _modulusUnit);
            string modeTag = _labels.Text(_validatedMaterial.IsShearModulusDerived
                ? EditorKeys.MaterialGDerivedTag
                : EditorKeys.MaterialGExplicitTag);
            return _labels.Format(
                EditorKeys.MaterialGSummary,
                displayG.ToString("F2", CultureInfo.InvariantCulture),
                ModulusUnitSymbol,
                _validatedMaterial.ShearModulusMpa.ToString("F2", CultureInfo.InvariantCulture),
                modeTag);
        }
    }

    public string CanonicalSummary => _validatedMaterial is null
        ? _labels.Text(EditorKeys.MaterialCanonicalInvalid)
        : _labels.Format(
            EditorKeys.MaterialCanonicalSummary,
            _validatedMaterial.ExMpa.ToString("G12", CultureInfo.InvariantCulture),
            _validatedMaterial.NuX.ToString("G12", CultureInfo.InvariantCulture),
            _validatedMaterial.ShearModulusMpa.ToString("F3", CultureInfo.InvariantCulture));

    public void ResetToDefaultSteel()
    {
        _suppressChangeNotification = true;
        try
        {
            _materialId = "steel-default";
            _materialName = "Default Isotropic Steel";
            _source = "Animusphere canonical default steel (E = 210000 MPa, nu = 0.3)";
            _modulusUnit = ModulusDisplayUnit.Megapascal;
            _youngsModulusText = EditorInputParsing.FormatNumber(ContractMetadata.DefaultSteelYoungsModulusMpa);
            _poissonsRatioText = EditorInputParsing.FormatNumber(ContractMetadata.DefaultSteelPoissonsRatio);
            _useExplicitShearModulus = false;
            _explicitShearModulusText = string.Empty;

            OnPropertyChanged(nameof(MaterialId));
            OnPropertyChanged(nameof(MaterialName));
            OnPropertyChanged(nameof(Source));
            OnPropertyChanged(nameof(ModulusUnit));
            OnPropertyChanged(nameof(ModulusUnitSymbol));
            OnPropertyChanged(nameof(YoungsModulusText));
            OnPropertyChanged(nameof(PoissonsRatioText));
            OnPropertyChanged(nameof(UseExplicitShearModulus));
            OnPropertyChanged(nameof(ExplicitShearModulusText));
        }
        finally
        {
            _suppressChangeNotification = false;
        }

        Revalidate(notifyParent: true, changeReason: "Material reset to default isotropic steel.");
    }

    /// <summary>
    /// Rejects attempts to unlock orthotropic material modeling in v1 desktop input.
    /// </summary>
    public Diagnostic RejectUnsupportedMaterialModel(MaterialModel requestedModel)
    {
        return Diagnostic.Create(
            EditorDiagnosticCodes.MaterialModelLocked,
            DiagnosticSeverity.Error,
            AnalysisStage.InputValidation,
            $"Material model '{requestedModel}' is locked in v1 desktop input. {LockedMaterialModelNotice}");
    }

    private void OnLabelsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(LockedMaterialModelNotice));
        OnPropertyChanged(nameof(DerivedShearModulusSummary));
        OnPropertyChanged(nameof(CanonicalSummary));
    }

    private void Revalidate(bool notifyParent, string? changeReason)
    {
        var diagnostics = new List<Diagnostic>();
        var fieldErrors = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);

        if (string.IsNullOrWhiteSpace(_materialId))
        {
            AddFieldError(fieldErrors, diagnostics, nameof(MaterialId), EditorDiagnosticCodes.InputRequired, "Material ID must be non-empty.");
        }

        if (string.IsNullOrWhiteSpace(_materialName))
        {
            AddFieldError(fieldErrors, diagnostics, nameof(MaterialName), EditorDiagnosticCodes.InputRequired, "Material name must be non-empty.");
        }

        if (string.IsNullOrWhiteSpace(_source))
        {
            AddFieldError(fieldErrors, diagnostics, nameof(Source), EditorDiagnosticCodes.InputRequired, "Material source note must be non-empty.");
        }

        double canonicalEMpa = 0.0;
        if (EditorInputParsing.TryParsePositiveDouble(_youngsModulusText, "Young's modulus E", ModulusUnitSymbol, out double parsedE, out Diagnostic? eError))
        {
            canonicalEMpa = EditorUnitConverter.ToCanonicalModulusMpa(parsedE, _modulusUnit);
            if (!double.IsFinite(canonicalEMpa) || canonicalEMpa <= 0.0)
            {
                AddFieldError(fieldErrors, diagnostics, nameof(YoungsModulusText), EditorDiagnosticCodes.OutOfRangeValue, "Young's modulus E overflows canonical MPa range.");
            }
        }
        else if (eError is not null)
        {
            AddFieldError(fieldErrors, diagnostics, nameof(YoungsModulusText), eError);
        }

        double nu = 0.0;
        if (EditorInputParsing.TryParseFiniteDouble(_poissonsRatioText, "Poisson's ratio ν", out double parsedNu, out Diagnostic? nuError))
        {
            if (parsedNu <= -1.0 || parsedNu >= 0.5)
            {
                AddFieldError(
                    fieldErrors,
                    diagnostics,
                    nameof(PoissonsRatioText),
                    EditorDiagnosticCodes.OutOfRangeValue,
                    $"Isotropic Poisson's ratio ν must satisfy -1 < ν < 0.5 (received {parsedNu.ToString("G12", CultureInfo.InvariantCulture)}).");
            }
            else
            {
                nu = parsedNu;
            }
        }
        else if (nuError is not null)
        {
            AddFieldError(fieldErrors, diagnostics, nameof(PoissonsRatioText), nuError);
        }

        double? explicitGMpa = null;
        if (_useExplicitShearModulus)
        {
            if (EditorInputParsing.TryParsePositiveDouble(_explicitShearModulusText, "Explicit shear modulus G", ModulusUnitSymbol, out double parsedG, out Diagnostic? gError))
            {
                double canonicalG = EditorUnitConverter.ToCanonicalModulusMpa(parsedG, _modulusUnit);
                if (!double.IsFinite(canonicalG) || canonicalG <= 0.0)
                {
                    AddFieldError(fieldErrors, diagnostics, nameof(ExplicitShearModulusText), EditorDiagnosticCodes.OutOfRangeValue, "Explicit shear modulus G overflows canonical MPa range.");
                }
                else
                {
                    explicitGMpa = canonicalG;
                }
            }
            else if (gError is not null)
            {
                AddFieldError(fieldErrors, diagnostics, nameof(ExplicitShearModulusText), gError);
            }
        }

        MaterialDefinition? built = null;
        if (diagnostics.Count == 0)
        {
            try
            {
                built = MaterialDefinition.CreateIsotropic(
                    id: _materialId.Trim(),
                    name: _materialName.Trim(),
                    youngsModulusMpa: canonicalEMpa,
                    poissonsRatio: nu,
                    source: _source.Trim(),
                    explicitShearModulusMpa: explicitGMpa);
            }
            catch (ArgumentException ex)
            {
                AddFieldError(
                    fieldErrors,
                    diagnostics,
                    _useExplicitShearModulus ? nameof(ExplicitShearModulusText) : nameof(YoungsModulusText),
                    EditorDiagnosticCodes.InconsistentShearModulus,
                    ex.Message);
            }
        }

        _validatedMaterial = built;
        _diagnostics = Array.AsReadOnly(diagnostics.ToArray());
        ReplaceErrors(fieldErrors);

        OnPropertyChanged(nameof(ValidatedMaterial));
        OnPropertyChanged(nameof(IsValid));
        OnPropertyChanged(nameof(Diagnostics));
        OnPropertyChanged(nameof(DerivedShearModulusSummary));
        OnPropertyChanged(nameof(CanonicalSummary));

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
