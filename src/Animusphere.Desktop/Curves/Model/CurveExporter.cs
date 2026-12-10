using System.Text;
using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.Curves.Model;

/// <summary>
/// Local-minimum marker only. It says "this sampled point is a local minimum of the plotted curve" and never
/// says local, distortional or global buckling.
/// </summary>
public sealed record CurveLocalMinimum(int OriginalModeNumber, int OriginalLengthIndex, double LengthMm, double LoadFactor);

public static class CurveLocalMinimumFinder
{
    /// <summary>
    /// Strict local minima among three consecutive Valid samples whose lengths ascend; endpoints, gaps and
    /// non-ascending series never qualify.
    /// </summary>
    public static IReadOnlyList<CurveLocalMinimum> Find(
        CurveDataset dataset,
        CurveVerticalAxisKind? verticalAxis = null,
        bool signatureOnly = false)
    {
        ArgumentNullException.ThrowIfNull(dataset);
        CurveVerticalAxisKind axis = verticalAxis ?? dataset.DefaultVerticalAxis;
        var result = new List<CurveLocalMinimum>();
        foreach (CurveSeries series in dataset.PlotSeries(signatureOnly))
        {
            IReadOnlyList<CurveSample> s = series.Samples;
            for (int i = 1; i < s.Count - 1; i++)
            {
                if (!s[i - 1].IsValid || !s[i].IsValid || !s[i + 1].IsValid)
                {
                    continue;
                }

                if (s[i].OriginalLengthIndex != s[i - 1].OriginalLengthIndex + 1
                    || s[i + 1].OriginalLengthIndex != s[i].OriginalLengthIndex + 1)
                {
                    continue;
                }

                if (!(s[i - 1].LengthMm < s[i].LengthMm && s[i].LengthMm < s[i + 1].LengthMm))
                {
                    continue;
                }

                if (s[i - 1].GetPlottedY(axis) is not { } prev ||
                    s[i].GetPlottedY(axis) is not { } cur ||
                    s[i + 1].GetPlottedY(axis) is not { } next)
                {
                    continue;
                }

                if (cur < prev && cur < next)
                {
                    result.Add(new CurveLocalMinimum(s[i].OriginalModeNumber, s[i].OriginalLengthIndex, s[i].LengthMm, cur));
                }
            }
        }

        return result;
    }
}

/// <summary>Plain-data export; provenance, units, length kind and original indices travel with every export.</summary>
public static class CurveExporter
{
    public const string CsvHeader =
        "result_id,dataset_id,model_id,source_kind,length_kind,original_length_index,original_mode_number,length_mm,load_factor,status,cluster_or_basis_id,note,point_buckling_status,critical_axial_force_n,critical_moment_mx_nmm,critical_moment_mz_nmm,critical_moment_mag_knm,critical_compressive_stress_mpa,scan_pass,is_signature_root";

    public const string LocalMinimumMeaning = "local minimum of the plotted curve; not a buckling-mode classification";

    public static string LengthKindToken(LengthParameterKind kind) => kind switch
    {
        LengthParameterKind.HalfWavelength => "half_wavelength",
        LengthParameterKind.PhysicalMemberLength => "physical_member_length",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    public static string ToCsv(CurveDataset dataset, CfsmModeEvidenceView? cfsm = null)
    {
        ArgumentNullException.ThrowIfNull(dataset);
        var sb = new StringBuilder();
        sb.Append("# source_kind=").Append(dataset.Provenance.SourceKind)
          .Append(" synthetic=").Append(dataset.IsSynthetic ? "true" : "false")
          .Append(" read_only_reference=").Append(dataset.Provenance.IsReadOnlyReference ? "true" : "false")
          .Append(" verified_trusted_manifest=").Append(dataset.Provenance.IsVerifiedTrustedManifest ? "true" : "false").Append('\n');
        if (dataset.Provenance.UnderlyingFrozenSourceKind is { } underlying || !string.IsNullOrWhiteSpace(dataset.Provenance.ImportChannel))
        {
            sb.Append("# underlying_frozen_source=").Append(dataset.Provenance.UnderlyingFrozenSourceKind?.ToString() ?? "none")
              .Append(" import_channel=").Append((dataset.Provenance.ImportChannel ?? string.Empty).Replace('\n', ' ').Replace('\r', ' ')).Append('\n');
        }
        sb.Append("# dataset_id=").Append(dataset.Provenance.DatasetId)
          .Append(" model_id=").Append(dataset.Provenance.ModelId)
          .Append(" digest_sha256=").Append(dataset.Provenance.ResultDigestSha256);
        if (!string.IsNullOrWhiteSpace(dataset.Provenance.UpstreamCommit))
        {
            sb.Append(" upstream_commit=").Append(dataset.Provenance.UpstreamCommit);
        }
        sb.Append('\n');
        sb.Append("# length_kind=").Append(LengthKindToken(dataset.LengthKind))
          .Append(" length_unit=mm load_factor_unit=dimensionless").Append('\n');
        sb.Append("# units_summary=").Append(dataset.Provenance.UnitsSummary.Replace('\n', ' ').Replace('\r', ' ')).Append('\n');
        sb.Append("# classification=").Append(dataset.ClassificationNotice.Replace('\n', ' ').Replace('\r', ' ')).Append('\n');
        var byLength = dataset.Scan?.Passes.SelectMany((pass, index) =>
            pass.HalfWavelengthsMm.Select(a => (Length: a, Pass: index))).ToDictionary(x => x.Length, x => x.Pass);
        var governing = dataset.SignatureSeries.SelectMany(s => s.Samples).Where(p => p.IsValid)
            .ToDictionary(p => p.OriginalLengthIndex, p => p.OriginalModeNumber);
        if (cfsm is not null)
            sb.Append("# cfsm_selection=").Append(JsonSerializer.Serialize(ExportCfsm(cfsm))).Append('\n');
        sb.Append(CsvHeader).Append('\n');
        foreach (CurveSeries series in dataset.Series)
        {
            foreach (CurveSample p in series.Samples)
            {
                sb.Append(Escape(dataset.Identity.ResultId)).Append(',')
                  .Append(Escape(dataset.Provenance.DatasetId)).Append(',')
                  .Append(Escape(dataset.Provenance.ModelId)).Append(',')
                  .Append(dataset.Provenance.SourceKind).Append(',')
                  .Append(LengthKindToken(dataset.LengthKind)).Append(',')
                  .Append(p.OriginalLengthIndex).Append(',')
                  .Append(p.OriginalModeNumber).Append(',')
                  .Append(CurveDataset.FormatNumber(p.LengthMm)).Append(',')
                  .Append(p.LoadFactor is { } v ? CurveDataset.FormatNumber(v) : string.Empty).Append(',')
                  .Append(p.Status).Append(',')
                  .Append(Escape(p.ClusterOrBasisId ?? string.Empty)).Append(',')
                  .Append(Escape(p.Note ?? string.Empty)).Append(',')
                  .Append(p.PointBucklingStatus?.ToString() ?? string.Empty).Append(',')
                  .Append(p.CriticalAxialForceN is { } ncr ? CurveDataset.FormatNumber(ncr) : string.Empty).Append(',')
                  .Append(p.CriticalMomentXMxNmm is { } mx ? CurveDataset.FormatNumber(mx) : string.Empty).Append(',')
                  .Append(p.CriticalMomentZMzNmm is { } mz ? CurveDataset.FormatNumber(mz) : string.Empty).Append(',')
                  .Append(p.CriticalMomentMagnitudeKnm is { } mm ? CurveDataset.FormatNumber(mm) : string.Empty).Append(',')
                  .Append(p.CriticalCompressiveStressMpa is { } stress ? CurveDataset.FormatNumber(stress) : string.Empty).Append(',')
                  .Append(byLength?.GetValueOrDefault(p.LengthMm).ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty).Append(',')
                  .Append(governing.GetValueOrDefault(p.OriginalLengthIndex) == p.OriginalModeNumber ? "true" : "false").Append('\n');
            }
        }

        return sb.ToString();
    }

    public static string ToJson(CurveDataset dataset, CfsmModeEvidenceView? cfsm = null)
    {
        ArgumentNullException.ThrowIfNull(dataset);
        var doc = new
        {
            resultId = dataset.Identity.ResultId,
            provenance = new
            {
                sourceKind = dataset.Provenance.SourceKind.ToString(),
                underlyingFrozenSourceKind = dataset.Provenance.UnderlyingFrozenSourceKind?.ToString(),
                isSynthetic = dataset.IsSynthetic,
                isVerifiedTrustedManifest = dataset.Provenance.IsVerifiedTrustedManifest,
                datasetId = dataset.Provenance.DatasetId,
                modelId = dataset.Provenance.ModelId,
                resultDigestSha256 = dataset.Provenance.ResultDigestSha256,
                unitsSummary = dataset.Provenance.UnitsSummary,
                isReadOnlyReference = dataset.Provenance.IsReadOnlyReference,
                importChannel = dataset.Provenance.ImportChannel,
                sourcePathOrManifestId = dataset.Provenance.SourcePathOrManifestId,
                upstreamCommit = dataset.Provenance.UpstreamCommit
            },
            lengthKind = LengthKindToken(dataset.LengthKind),
            lengthUnit = "mm",
            loadFactorUnit = "dimensionless",
            projectVersion = dataset.BoundProjectVersion,
            classificationNotice = dataset.ClassificationNotice,
            scan = dataset.Scan,
            cfsmSelection = cfsm is null ? null : ExportCfsm(cfsm),
            series = dataset.Series.Select(s => new
            {
                originalModeNumber = s.OriginalModeNumber,
                samples = s.Samples.Select(p => new
                {
                    originalLengthIndex = p.OriginalLengthIndex,
                    lengthMm = p.LengthMm,
                    loadFactor = p.LoadFactor,
                    status = p.Status.ToString(),
                    pointBucklingStatus = p.PointBucklingStatus?.ToString(),
                    criticalAxialForceN = p.CriticalAxialForceN,
                    criticalMomentXMxNmm = p.CriticalMomentXMxNmm,
                    criticalMomentZMzNmm = p.CriticalMomentZMzNmm,
                    criticalMomentMagnitudeKnm = p.CriticalMomentMagnitudeKnm,
                    criticalCompressiveStressMpa = p.CriticalCompressiveStressMpa,
                    clusterOrBasisId = p.ClusterOrBasisId,
                    note = p.Note
                })
            }),
            localMinima = CurveLocalMinimumFinder.Find(dataset).Select(c => new
            {
                originalModeNumber = c.OriginalModeNumber,
                originalLengthIndex = c.OriginalLengthIndex,
                lengthMm = c.LengthMm,
                loadFactor = c.LoadFactor,
                meaning = LocalMinimumMeaning
            })
        };

        return JsonSerializer.Serialize(doc, new JsonSerializerOptions { WriteIndented = true });
    }

    private static object ExportCfsm(CfsmModeEvidenceView view) => new
    {
        // The edit version guards live selection. Export only the identity that survives project reopen.
        selection = new
        {
            view.Selection.SourceKind,
            view.Selection.DatasetId,
            view.Selection.ModelId,
            view.Selection.ResultDigestSha256,
            view.Selection.LengthKind,
            view.Selection.OriginalLengthIndex,
            view.Selection.DisplayLengthOrdinal,
            view.Selection.OriginalModeNumber,
            view.Selection.ClusterOrBasisId
        },
        computedEvidence = new
        {
            status = view.Decomposition.Status.ToString(),
            view.Decomposition.OriginalModeNumbers,
            view.Decomposition.ClusterId,
            contributions = view.Decomposition.Contributions.Select(c => new
            {
                group = c.Group.ToString(), c.ParticipationPercent, c.BasisRank
            }),
            projection = view.Decomposition.Evidence,
            view.Decomposition.Diagnostics
        },
        manualAnnotation = view.ManualAnnotation is { } annotation ? new
        {
            judgment = annotation.Judgment.ToString(), annotation.Reason, annotation.RecordedUtc
        } : null
    };

    private static string Escape(string s)
        => s.IndexOfAny([',', '"', '\n', '\r']) < 0 ? s : "\"" + s.Replace("\"", "\"\"") + "\"";
}
