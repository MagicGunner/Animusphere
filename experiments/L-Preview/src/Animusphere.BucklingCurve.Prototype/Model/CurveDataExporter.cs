using System.Text;
using System.Text.Json;

namespace Animusphere.BucklingCurve.Prototype.Model;

/// <summary>Plain-data export of a dataset. The provenance and length kind travel with every export.</summary>
public static class CurveDataExporter
{
    public const string CsvHeader = "dataset_id,provenance,length_kind,mode,point_index,length_mm,load_factor,status,note";

    public static string ToCsv(BucklingCurveDataset dataset)
    {
        ArgumentNullException.ThrowIfNull(dataset);
        var sb = new StringBuilder();
        sb.Append("# ").Append(dataset.ProvenanceBanner).Append('\n');
        sb.Append("# length_kind=").Append(LengthKindText.Token(dataset.LengthKind))
          .Append(" units=mm load_factor=dimensionless").Append('\n');
        sb.Append(CsvHeader).Append('\n');
        foreach (var s in dataset.Series)
        {
            for (int i = 0; i < s.Points.Count; i++)
            {
                var p = s.Points[i];
                sb.Append(Escape(dataset.Id)).Append(',')
                  .Append(dataset.Provenance).Append(',')
                  .Append(LengthKindText.Token(dataset.LengthKind)).Append(',')
                  .Append(s.ModeNumber).Append(',')
                  .Append(i).Append(',')
                  .Append(BucklingCurveDataset.FormatNumber(p.LengthMm)).Append(',')
                  .Append(p.LoadFactor is { } v ? BucklingCurveDataset.FormatNumber(v) : string.Empty).Append(',')
                  .Append(p.Status).Append(',')
                  .Append(Escape(p.Note ?? string.Empty)).Append('\n');
            }
        }

        return sb.ToString();
    }

    public static string ToJson(BucklingCurveDataset dataset)
    {
        ArgumentNullException.ThrowIfNull(dataset);
        var doc = new
        {
            id = dataset.Id,
            title = dataset.Title,
            provenance = dataset.Provenance.ToString(),
            isSynthetic = dataset.IsSynthetic,
            lengthKind = LengthKindText.Token(dataset.LengthKind),
            lengthUnit = "mm",
            note = dataset.Note,
            series = dataset.Series.Select(s => new
            {
                mode = s.ModeNumber,
                points = s.Points.Select((p, i) => new
                {
                    index = i,
                    lengthMm = p.LengthMm,
                    loadFactor = p.LoadFactor,
                    status = p.Status.ToString(),
                    note = p.Note
                })
            }),
            criticalCandidates = CriticalCandidateFinder.Find(dataset).Select(c => new
            {
                mode = c.ModeNumber,
                pointIndex = c.PointIndex,
                lengthMm = c.LengthMm,
                loadFactor = c.LoadFactor,
                meaning = "local minimum of the plotted curve; not a buckling-mode classification"
            })
        };

        return JsonSerializer.Serialize(doc, new JsonSerializerOptions { WriteIndented = true });
    }

    private static string Escape(string s)
        => s.IndexOfAny([',', '"', '\n', '\r']) < 0 ? s : "\"" + s.Replace("\"", "\"\"") + "\"";
}
