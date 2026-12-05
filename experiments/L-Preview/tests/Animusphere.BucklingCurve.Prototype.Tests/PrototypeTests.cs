using Animusphere.BucklingCurve.Prototype.Model;
using Animusphere.BucklingCurve.Prototype.Plot;
using Avalonia;
using Xunit;

namespace Animusphere.BucklingCurve.Prototype.Tests;

public sealed class DatasetAndExportTests
{
    [Fact]
    public void Valid_point_requires_positive_finite_load_factor()
    {
        Assert.Throws<ArgumentException>(() => new CurvePoint(10, null));
        Assert.Throws<ArgumentException>(() => new CurvePoint(10, -1));
        Assert.Throws<ArgumentException>(() => new CurvePoint(10, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CurvePoint(0, 1));
        _ = new CurvePoint(10, null, PointStatus.Failed);
    }

    [Fact]
    public void Series_must_be_strictly_ascending_in_length()
    {
        Assert.Throws<ArgumentException>(() => new CurveSeries(1, [new CurvePoint(20, 1), new CurvePoint(10, 1)]));
        Assert.Throws<ArgumentException>(() => new CurveSeries(1, [new CurvePoint(10, 1), new CurvePoint(10, 2)]));
    }

    [Fact]
    public void All_factory_datasets_are_marked_synthetic()
    {
        var all = SyntheticDatasetFactory.CreateAll();
        Assert.All(all, d =>
        {
            Assert.True(d.IsSynthetic);
            Assert.Contains("SYNTHETIC", d.ProvenanceBanner);
            Assert.StartsWith("SYN-", d.Id);
            Assert.Contains("SYNTHETIC", d.Title);
        });
    }

    [Fact]
    public void Length_kind_is_dataset_level_and_changes_axis_semantics()
    {
        var hw = SyntheticDatasetFactory.CreateSignature();
        var ml = SyntheticDatasetFactory.CreateMember();
        Assert.Equal(LengthKind.HalfWavelength, hw.LengthKind);
        Assert.Equal(LengthKind.MemberLength, ml.LengthKind);
        Assert.Contains("Half-wavelength", hw.AxisTitle);
        Assert.Contains("Member length", ml.AxisTitle);
        Assert.Contains("half_wavelength", CurveDataExporter.ToCsv(hw));
        Assert.Contains("member_length", CurveDataExporter.ToCsv(ml));
        Assert.DoesNotContain("member_length", CurveDataExporter.ToCsv(hw));
    }

    [Fact]
    public void Failure_dataset_contains_every_non_valid_status()
    {
        var d = SyntheticDatasetFactory.CreateWithFailures();
        var statuses = d.Series.SelectMany(s => s.Points).Select(p => p.Status).ToHashSet();
        Assert.Contains(PointStatus.Failed, statuses);
        Assert.Contains(PointStatus.NotConverged, statuses);
        Assert.Contains(PointStatus.Missing, statuses);
    }

    [Fact]
    public void Csv_export_has_provenance_header_and_one_row_per_point()
    {
        var d = SyntheticDatasetFactory.CreateWithFailures();
        string csv = CurveDataExporter.ToCsv(d);
        var lines = csv.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.StartsWith("# SYNTHETIC", lines[0]);
        Assert.Equal(CurveDataExporter.CsvHeader, lines[2]);
        Assert.Equal(d.Series.Sum(s => s.Points.Count), lines.Length - 3);
        Assert.Contains(",Failed,", csv);
        Assert.Contains(",NotConverged,", csv);
        Assert.Contains(",Missing,", csv);
        Assert.DoesNotContain(";", lines[3]);
    }

    [Fact]
    public void Json_export_round_trips_and_labels_candidates_as_unclassified()
    {
        var d = SyntheticDatasetFactory.CreateSignature();
        using var doc = System.Text.Json.JsonDocument.Parse(CurveDataExporter.ToJson(d));
        var root = doc.RootElement;
        Assert.True(root.GetProperty("isSynthetic").GetBoolean());
        Assert.Equal("half_wavelength", root.GetProperty("lengthKind").GetString());
        Assert.Equal(d.Series.Count, root.GetProperty("series").GetArrayLength());
        var cands = root.GetProperty("criticalCandidates");
        Assert.True(cands.GetArrayLength() > 0);
        Assert.Contains("not a buckling-mode classification", cands[0].GetProperty("meaning").GetString());
    }
}

public sealed class CandidateTests
{
    private static CurveSeries S(params (double L, double? V, PointStatus St)[] pts)
        => new(1, pts.Select(p => new CurvePoint(p.L, p.V, p.St)).ToArray());

    private const PointStatus V = PointStatus.Valid;

    [Fact]
    public void Finds_interior_strict_local_minimum_only()
    {
        var s = S((1, 5, V), (2, 3, V), (3, 4, V), (4, 6, V), (5, 2, V), (6, 7, V));
        var c = CriticalCandidateFinder.Find(s);
        Assert.Equal([1, 4], c.Select(x => x.PointIndex));
    }

    [Fact]
    public void Monotonic_curve_and_endpoints_give_no_candidate()
    {
        Assert.Empty(CriticalCandidateFinder.Find(S((1, 5, V), (2, 4, V), (3, 3, V))));
    }

    [Fact]
    public void Gaps_and_invalid_neighbours_never_produce_a_candidate()
    {
        var s = S((1, 5, V), (2, 3, V), (3, null, PointStatus.Failed), (4, 4, V), (5, 3.5, V));
        Assert.Empty(CriticalCandidateFinder.Find(s));
    }

    [Fact]
    public void Synthetic_signature_dataset_has_candidates_for_dip_modes()
    {
        var c = CriticalCandidateFinder.Find(SyntheticDatasetFactory.CreateSignature());
        Assert.Contains(c, x => x.ModeNumber == 1);
        Assert.Contains(c, x => x.ModeNumber == 2);
    }
}

public sealed class PlotViewTests
{
    [Theory]
    [InlineData(AxisScale.Linear)]
    [InlineData(AxisScale.Log)]
    public void Map_and_unmap_round_trip(AxisScale scale)
    {
        var v = new PlotView();
        v.Fit(scale, scale, 10, 10000, 0.5, 8);
        double x = v.MapX(250, 76, 700);
        Assert.Equal(250, v.UnmapX(x, 76, 700), 6);
        double y = v.MapY(2.5, 48, 400);
        Assert.Equal(2.5, v.UnmapY(y, 48, 400), 6);
    }

    [Fact]
    public void Log_axis_places_decades_at_equal_screen_spacing()
    {
        var v = new PlotView();
        v.Fit(AxisScale.Log, AxisScale.Linear, 10, 10000, 1, 2);
        double a = v.MapX(10, 0, 600), b = v.MapX(100, 0, 600), c = v.MapX(1000, 0, 600);
        Assert.Equal(b - a, c - b, 6);
    }

    [Fact]
    public void Zoom_keeps_the_anchor_point_fixed_on_screen()
    {
        var v = new PlotView();
        v.Fit(AxisScale.Log, AxisScale.Linear, 10, 10000, 1, 5);
        double before = v.UnmapX(76 + 0.3 * 700, 76, 700);
        v.Zoom(2.0, 0.3, 0.4);
        double after = v.UnmapX(76 + 0.3 * 700, 76, 700);
        Assert.Equal(before, after, 6);
        double span = v.TXMax - v.TXMin;
        Assert.True(span < 4);
    }

    [Fact]
    public void Axis_restricted_zoom_leaves_other_axis_untouched()
    {
        var v = new PlotView();
        v.Fit(AxisScale.Linear, AxisScale.Linear, 0, 10, 0, 10);
        double ys = v.TYMax - v.TYMin;
        v.Zoom(2, 0.5, 0.5, zoomX: true, zoomY: false);
        Assert.Equal(ys, v.TYMax - v.TYMin, 9);
    }

    [Fact]
    public void Pan_moves_data_with_the_pointer()
    {
        var v = new PlotView();
        v.Fit(AxisScale.Linear, AxisScale.Linear, 0, 10, 0, 10);
        double xBefore = v.MapX(5, 0, 100);
        v.Pan(0.1, 0.0);
        Assert.Equal(xBefore + 10, v.MapX(5, 0, 100), 6);
        double yBefore = v.MapY(5, 0, 100);
        v.Pan(0, 0.1);
        Assert.Equal(yBefore + 10, v.MapY(5, 0, 100), 6);
    }

    [Fact]
    public void Non_positive_values_are_not_plottable_on_log_axis()
    {
        Assert.False(PlotView.IsPlottable(AxisScale.Log, 0));
        Assert.False(PlotView.IsPlottable(AxisScale.Log, -1));
        Assert.True(PlotView.IsPlottable(AxisScale.Linear, 0));
        Assert.False(PlotView.IsPlottable(AxisScale.Linear, double.NaN));
    }

    [Fact]
    public void Log_ticks_are_decades_with_minor_lines()
    {
        var ticks = AxisTicks.Generate(AxisScale.Log, 1, 4);
        Assert.Equal([10.0, 100.0, 1000.0, 10000.0], ticks.Where(t => t.IsMajor).Select(t => t.Value));
        Assert.Contains(ticks, t => !t.IsMajor && Math.Abs(t.Value - 300) < 1e-9);
    }

    [Fact]
    public void Linear_ticks_use_nice_steps()
    {
        var majors = AxisTicks.Generate(AxisScale.Linear, 0, 10, 5).Where(t => t.IsMajor).Select(t => t.Value).ToArray();
        Assert.Equal([0.0, 2.0, 4.0, 6.0, 8.0, 10.0], majors);
    }
}

public sealed class HitTestTests
{
    private static PlotLayout Layout(BucklingCurveDataset ds, AxisScale xs = AxisScale.Log)
    {
        var view = new PlotView();
        var b = ds.ValidBounds()!.Value;
        view.Fit(xs, AxisScale.Linear, b.XMin, b.XMax, b.YMin, b.YMax);
        var rows = ds.Series.Where(s => s.Points.Any(p => !p.IsValid)).Select((s, i) => (s.ModeNumber, i)).ToDictionary(t => t.ModeNumber, t => t.i);
        return new PlotLayout(new Rect(76, 48, 700, 400), new Rect(76, 450, 700, rows.Count * PlotLayout.StripRowHeight), view, rows);
    }

    [Fact]
    public void Hits_nearest_valid_point_within_radius()
    {
        var ds = SyntheticDatasetFactory.CreateSignature();
        var layout = Layout(ds);
        var target = ds.Series[1].Points[30];
        var at = layout.ToScreen(target.LengthMm, target.LoadFactor!.Value);
        var hit = PlotHitTester.Find(layout, ds, new HashSet<int>(), at + new Point(2, 2));
        Assert.NotNull(hit);
        Assert.Equal(2, hit.ModeNumber);
        Assert.Equal(30, hit.PointIndex);
        Assert.False(hit.InStatusStrip);
        Assert.Null(PlotHitTester.Find(layout, ds, new HashSet<int>(), new Point(5, 5)));
    }

    [Fact]
    public void Hidden_series_are_not_hit()
    {
        var ds = SyntheticDatasetFactory.CreateSignature();
        var layout = Layout(ds);
        var p = ds.Series[0].Points[10];
        var at = layout.ToScreen(p.LengthMm, p.LoadFactor!.Value);
        var hit = PlotHitTester.Find(layout, ds, new HashSet<int> { 1 }, at, 1);
        Assert.True(hit is null || hit.ModeNumber != 1);
    }

    [Fact]
    public void Failed_points_are_hit_in_the_status_strip()
    {
        var ds = SyntheticDatasetFactory.CreateWithFailures();
        var layout = Layout(ds);
        var failed = ds.Series[0].Points[12];
        var at = new Point(layout.ScreenX(failed.LengthMm), layout.StripY(1));
        var hit = PlotHitTester.Find(layout, ds, new HashSet<int>(), at, 3);
        Assert.NotNull(hit);
        Assert.True(hit.InStatusStrip);
        Assert.Equal(PointStatus.Failed, hit.Point.Status);
    }
}

public sealed class ModeLinkTests
{
    private sealed class Recorder : IModeViewLink
    {
        public List<ModeLinkRequest?> Requests { get; } = [];
        public void OnPointSelected(ModeLinkRequest? request) => Requests.Add(request);
    }

    [Fact]
    public void Selection_emits_requests_with_semantic_length_kind_and_status()
    {
        var rec = new Recorder();
        var control = new BucklingCurveControl { ModeLink = rec, Dataset = SyntheticDatasetFactory.CreateWithFailures() };

        Assert.True(control.SelectPoint(1, 5));
        Assert.True(control.SelectPoint(1, 12));
        control.ClearSelection();

        Assert.Equal(3, rec.Requests.Count);
        var valid = rec.Requests[0]!;
        Assert.True(valid.HasModeData);
        Assert.True(valid.IsSynthetic);
        Assert.Equal(LengthKind.HalfWavelength, valid.LengthKind);
        Assert.Equal(SyntheticDatasetFactory.FailureId, valid.DatasetId);
        var failed = rec.Requests[1]!;
        Assert.False(failed.HasModeData);
        Assert.Equal(PointStatus.Failed, failed.Status);
        Assert.Null(rec.Requests[2]);
    }

    [Fact]
    public void Selecting_out_of_range_point_is_rejected()
    {
        var control = new BucklingCurveControl { Dataset = SyntheticDatasetFactory.CreateSignature() };
        Assert.False(control.SelectPoint(99, 0));
        Assert.False(control.SelectPoint(1, 9999));
        Assert.Null(control.Selection);
    }
}
