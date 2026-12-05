using System.Globalization;
using Animusphere.Cufsm.Engineering;

namespace Animusphere.Desktop.Editor;

/// <summary>
/// Strict invariant-culture numeric and list parsers for desktop engineering forms.
/// Rejects NaN, Infinity, non-numeric tokens, zero/negative values where disallowed,
/// and non-ascending or duplicate longitudinal terms.
/// </summary>
public static class EditorInputParsing
{
    private static readonly char[] ListSeparators = [',', ';', ' ', '\t', '\r', '\n'];

    public static bool TryParseFiniteDouble(
        string? text,
        string fieldLabel,
        out double value,
        out Diagnostic? error)
    {
        value = 0.0;
        if (string.IsNullOrWhiteSpace(text))
        {
            error = Diagnostic.Create(
                EditorDiagnosticCodes.InputRequired,
                DiagnosticSeverity.Error,
                AnalysisStage.InputValidation,
                $"{fieldLabel} is required.");
            return false;
        }

        string trimmed = text.Trim();
        if (!double.TryParse(
                trimmed,
                NumberStyles.Float | NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture,
                out double parsed) ||
            !double.IsFinite(parsed))
        {
            error = Diagnostic.Create(
                EditorDiagnosticCodes.InvalidNumber,
                DiagnosticSeverity.Error,
                AnalysisStage.InputValidation,
                $"{fieldLabel} must be a finite real number (received '{trimmed}').");
            return false;
        }

        value = parsed == 0.0 ? 0.0 : parsed;
        error = null;
        return true;
    }

    public static bool TryParsePositiveDouble(
        string? text,
        string fieldLabel,
        string unit,
        out double value,
        out Diagnostic? error)
    {
        if (!TryParseFiniteDouble(text, fieldLabel, out value, out error))
        {
            return false;
        }

        if (value <= 0.0)
        {
            error = Diagnostic.Create(
                EditorDiagnosticCodes.NonPositiveValue,
                DiagnosticSeverity.Error,
                AnalysisStage.InputValidation,
                $"{fieldLabel} must be strictly positive (> 0 {unit}).",
                numericValue: value,
                unit: unit);
            return false;
        }

        return true;
    }

    public static bool TryParseNonNegativeDouble(
        string? text,
        string fieldLabel,
        string unit,
        out double value,
        out Diagnostic? error)
    {
        if (!TryParseFiniteDouble(text, fieldLabel, out value, out error))
        {
            return false;
        }

        if (value < 0.0)
        {
            error = Diagnostic.Create(
                EditorDiagnosticCodes.NegativeValue,
                DiagnosticSeverity.Error,
                AnalysisStage.InputValidation,
                $"{fieldLabel} cannot be negative (>= 0 {unit}).",
                numericValue: value,
                unit: unit);
            return false;
        }

        return true;
    }

    public static bool TryParseIntInRange(
        string? text,
        string fieldLabel,
        int minInclusive,
        int maxInclusive,
        out int value,
        out Diagnostic? error)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            error = Diagnostic.Create(
                EditorDiagnosticCodes.InputRequired,
                DiagnosticSeverity.Error,
                AnalysisStage.InputValidation,
                $"{fieldLabel} is required.");
            return false;
        }

        string trimmed = text.Trim();
        if (!int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
        {
            error = Diagnostic.Create(
                EditorDiagnosticCodes.InvalidInteger,
                DiagnosticSeverity.Error,
                AnalysisStage.InputValidation,
                $"{fieldLabel} must be an integer (received '{trimmed}').");
            return false;
        }

        if (parsed < minInclusive || parsed > maxInclusive)
        {
            error = Diagnostic.Create(
                EditorDiagnosticCodes.OutOfRangeValue,
                DiagnosticSeverity.Error,
                AnalysisStage.InputValidation,
                $"{fieldLabel} must be in [{minInclusive}, {maxInclusive}] (received {parsed}).",
                numericValue: parsed,
                unit: CanonicalUnits.Dimensionless);
            return false;
        }

        value = parsed;
        error = null;
        return true;
    }

    /// <summary>
    /// Parses positive finite half-wavelengths in the active display unit and converts them to canonical mm.
    /// </summary>
    public static bool TryParseHalfWavelengthListMm(
        string? text,
        LengthDisplayUnit unit,
        out IReadOnlyList<double> halfWavelengthsMm,
        out IReadOnlyList<Diagnostic> diagnostics)
    {
        var errors = new List<Diagnostic>();
        halfWavelengthsMm = [];

        if (string.IsNullOrWhiteSpace(text))
        {
            errors.Add(Diagnostic.Create(
                EditorDiagnosticCodes.HalfWavelengthListInvalid,
                DiagnosticSeverity.Error,
                AnalysisStage.InputValidation,
                "At least one positive half-wavelength is required for Signature Curve analysis."));
            diagnostics = errors;
            return false;
        }

        string[] tokens = text.Split(ListSeparators, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
        {
            errors.Add(Diagnostic.Create(
                EditorDiagnosticCodes.HalfWavelengthListInvalid,
                DiagnosticSeverity.Error,
                AnalysisStage.InputValidation,
                "Half-wavelength list contains no numeric entries."));
            diagnostics = errors;
            return false;
        }

        string unitSymbol = EditorUnitConverter.GetSymbol(unit);
        var valuesMm = new List<double>(tokens.Length);
        for (int i = 0; i < tokens.Length; i++)
        {
            string token = tokens[i];
            if (!double.TryParse(token, NumberStyles.Float | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out double raw) ||
                !double.IsFinite(raw))
            {
                errors.Add(Diagnostic.Create(
                    EditorDiagnosticCodes.HalfWavelengthListInvalid,
                    DiagnosticSeverity.Error,
                    AnalysisStage.InputValidation,
                    $"Half-wavelength entry #{i + 1} ('{token}') is not a finite number."));
                continue;
            }

            if (raw <= 0.0)
            {
                errors.Add(Diagnostic.Create(
                    EditorDiagnosticCodes.HalfWavelengthListInvalid,
                    DiagnosticSeverity.Error,
                    AnalysisStage.InputValidation,
                    $"Half-wavelength entry #{i + 1} ({raw} {unitSymbol}) must be strictly positive.",
                    numericValue: raw,
                    unit: unitSymbol));
                continue;
            }

            double mm = EditorUnitConverter.ToCanonicalLengthMm(raw, unit);
            if (!double.IsFinite(mm) || mm <= 0.0)
            {
                errors.Add(Diagnostic.Create(
                    EditorDiagnosticCodes.HalfWavelengthListInvalid,
                    DiagnosticSeverity.Error,
                    AnalysisStage.InputValidation,
                    $"Half-wavelength entry #{i + 1} overflows canonical millimeter range.",
                    unit: CanonicalUnits.Length));
                continue;
            }

            valuesMm.Add(mm);
        }

        if (errors.Count > 0)
        {
            diagnostics = errors;
            return false;
        }

        halfWavelengthsMm = Array.AsReadOnly(valuesMm.ToArray());
        diagnostics = [];
        return true;
    }

    /// <summary>
    /// Generates a logarithmically spaced half-wavelength list in canonical mm.
    /// </summary>
    public static bool TryGenerateLogHalfWavelengthsMm(
        double minHalfWavelengthMm,
        double maxHalfWavelengthMm,
        int pointCount,
        out IReadOnlyList<double> halfWavelengthsMm,
        out Diagnostic? error)
    {
        halfWavelengthsMm = [];
        if (!double.IsFinite(minHalfWavelengthMm) || minHalfWavelengthMm <= 0.0)
        {
            error = Diagnostic.Create(
                EditorDiagnosticCodes.LogSweepRangeInvalid,
                DiagnosticSeverity.Error,
                AnalysisStage.InputValidation,
                "Log sweep minimum half-wavelength must be strictly positive.",
                unit: CanonicalUnits.Length);
            return false;
        }

        if (!double.IsFinite(maxHalfWavelengthMm) || maxHalfWavelengthMm <= minHalfWavelengthMm)
        {
            error = Diagnostic.Create(
                EditorDiagnosticCodes.LogSweepRangeInvalid,
                DiagnosticSeverity.Error,
                AnalysisStage.InputValidation,
                "Log sweep maximum half-wavelength must be strictly greater than minimum half-wavelength.",
                unit: CanonicalUnits.Length);
            return false;
        }

        if (pointCount < 2 || pointCount > 2000)
        {
            error = Diagnostic.Create(
                EditorDiagnosticCodes.LogSweepRangeInvalid,
                DiagnosticSeverity.Error,
                AnalysisStage.InputValidation,
                "Log sweep point count must be in [2, 2000].",
                numericValue: pointCount,
                unit: CanonicalUnits.Dimensionless);
            return false;
        }

        var result = new double[pointCount];
        double logMin = Math.Log10(minHalfWavelengthMm);
        double logMax = Math.Log10(maxHalfWavelengthMm);
        for (int i = 0; i < pointCount; i++)
        {
            double alpha = (double)i / (pointCount - 1);
            result[i] = i == 0
                ? minHalfWavelengthMm
                : i == pointCount - 1
                    ? maxHalfWavelengthMm
                    : Math.Pow(10.0, logMin + ((logMax - logMin) * alpha));
        }

        halfWavelengthsMm = Array.AsReadOnly(result);
        error = null;
        return true;
    }

    /// <summary>
    /// Parses strictly ascending positive integer longitudinal terms (e.g. "1, 2, 3, 5" or "1-5, 8").
    /// Rejects zero, negative values, duplicates, non-ascending order, and malformed tokens.
    /// </summary>
    public static bool TryParseStrictLongitudinalTerms(
        string? text,
        out IReadOnlyList<int> terms,
        out IReadOnlyList<Diagnostic> diagnostics)
    {
        var errors = new List<Diagnostic>();
        terms = [];

        if (string.IsNullOrWhiteSpace(text))
        {
            errors.Add(Diagnostic.Create(
                EditorDiagnosticCodes.LongitudinalTermsInvalid,
                DiagnosticSeverity.Error,
                AnalysisStage.InputValidation,
                "At least one positive integer longitudinal term (m >= 1) is required."));
            diagnostics = errors;
            return false;
        }

        string[] tokens = text.Split(ListSeparators, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
        {
            errors.Add(Diagnostic.Create(
                EditorDiagnosticCodes.LongitudinalTermsInvalid,
                DiagnosticSeverity.Error,
                AnalysisStage.InputValidation,
                "Longitudinal term list is empty."));
            diagnostics = errors;
            return false;
        }

        var parsedTerms = new List<int>();
        foreach (string token in tokens)
        {
            int dashIndex = token.IndexOf('-', startIndex: 1);
            if (dashIndex > 0 && token.IndexOf('-', dashIndex + 1) < 0)
            {
                string startPart = token[..dashIndex];
                string endPart = token[(dashIndex + 1)..];
                if (!int.TryParse(startPart, NumberStyles.Integer, CultureInfo.InvariantCulture, out int start) ||
                    !int.TryParse(endPart, NumberStyles.Integer, CultureInfo.InvariantCulture, out int end))
                {
                    errors.Add(Diagnostic.Create(
                        EditorDiagnosticCodes.LongitudinalTermsInvalid,
                        DiagnosticSeverity.Error,
                        AnalysisStage.InputValidation,
                        $"Invalid longitudinal term range '{token}'."));
                    continue;
                }

                if (start < 1 || end < start || (end - start) > 500)
                {
                    errors.Add(Diagnostic.Create(
                        EditorDiagnosticCodes.LongitudinalTermsInvalid,
                        DiagnosticSeverity.Error,
                        AnalysisStage.InputValidation,
                        $"Longitudinal term range '{token}' must satisfy 1 <= start <= end and span <= 500 terms."));
                    continue;
                }

                for (int m = start; m <= end; m++)
                {
                    parsedTerms.Add(m);
                }

                continue;
            }

            if (!int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out int term))
            {
                errors.Add(Diagnostic.Create(
                    EditorDiagnosticCodes.LongitudinalTermsInvalid,
                    DiagnosticSeverity.Error,
                    AnalysisStage.InputValidation,
                    $"Longitudinal term '{token}' is not a valid integer."));
                continue;
            }

            if (term < 1)
            {
                errors.Add(Diagnostic.Create(
                    EditorDiagnosticCodes.LongitudinalTermsInvalid,
                    DiagnosticSeverity.Error,
                    AnalysisStage.InputValidation,
                    $"Longitudinal term '{term}' must be a positive integer (m >= 1).",
                    numericValue: term,
                    unit: CanonicalUnits.Dimensionless));
                continue;
            }

            parsedTerms.Add(term);
        }

        if (errors.Count > 0)
        {
            diagnostics = errors;
            return false;
        }

        for (int i = 1; i < parsedTerms.Count; i++)
        {
            if (parsedTerms[i] <= parsedTerms[i - 1])
            {
                errors.Add(Diagnostic.Create(
                    EditorDiagnosticCodes.LongitudinalTermsInvalid,
                    DiagnosticSeverity.Error,
                    AnalysisStage.InputValidation,
                    $"Longitudinal terms must be strictly ascending without duplicates (found {parsedTerms[i]} after {parsedTerms[i - 1]})."));
                diagnostics = errors;
                return false;
            }
        }

        terms = Array.AsReadOnly(parsedTerms.ToArray());
        diagnostics = [];
        return true;
    }

    public static string FormatNumber(double value)
        => (value == 0.0 ? 0.0 : value).ToString("G12", CultureInfo.InvariantCulture);
}
