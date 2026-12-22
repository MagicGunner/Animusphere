using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;

namespace Animusphere.Cufsm.Geometry;

internal static partial class PresetSectionMeshGenerator
{
    private readonly record struct Point(double X, double Z)
    {
        public static Point operator +(Point p, Point q) => new(p.X + q.X, p.Z + q.Z);
        public static Point operator -(Point p, Point q) => new(p.X - q.X, p.Z - q.Z);
        public static Point operator *(Point p, double scale) => new(p.X * scale, p.Z * scale);
        public double Dot(Point q) => X * q.X + Z * q.Z;
        public double Cross(Point q) => X * q.Z - Z * q.X;
    }

    // Outer vertices in x,z (mm), starting at the right end of the top flat.
    private static Point[] RegularPolygon(int n, double acrossFlatsMm)
    {
        double radius = (acrossFlatsMm / 2) / double.CosPi(1.0 / n);
        var vertices = new Point[n];
        for (int i = 0; i < n; ++i)
        {
            var (sin, cos) = double.SinCosPi((2.0 * i - 1) / n);
            vertices[i] = new Point(-sin * radius, cos * radius);
        }

        return vertices;
    }

    private static Point[] ChamferedRectangle(ChamferedOctagonalTubeSectionParameters p)
    {
        double x = p.OuterWidthMm / 2;
        double z = p.OuterHeightMm / 2;
        double a = x - p.ChamferXMm;
        double b = z - p.ChamferYMm;
        return [new(a, z), new(-a, z), new(-x, b), new(-x, -b),
                new(-a, -z), new(a, -z), new(x, -b), new(x, b)];
    }

    private static GeneratedPresetMesh GenerateOctagon(OctagonalTubeSectionParameters p, CancellationToken token)
    {
        Point[] vertices = p switch
        {
            RegularOctagonalTubeSectionParameters regular =>
                RegularPolygon(RegularOctagonalTubeSectionParameters.SideCount, regular.OuterAcrossFlatsMm),
            ChamferedOctagonalTubeSectionParameters chamfered => ChamferedRectangle(chamfered),
            _ => throw new ArgumentOutOfRangeException(nameof(p))
        };
        var diagnostics = new List<Diagnostic>();
        var corner = ResolveCornerRadius(p.OuterCornerRadiusMm, CornerRadiusBasis.OuterRadius,
            p.ThicknessMm, p.CornerSubdivisions, diagnostics);

        GeneratedPresetMesh Reject(string code, string reason)
        {
            diagnostics.Add(Diagnostic.Create(code, DiagnosticSeverity.Error, AnalysisStage.Geometry, reason));
            return FailedPreset(p.TemplateVersion, diagnostics);
        }

        if (HasErrors(diagnostics))
            return FailedPreset(p.TemplateVersion, diagnostics);
        if (p is ChamferedOctagonalTubeSectionParameters c &&
            (c.ChamferXMm >= c.OuterWidthMm / 2 || c.ChamferYMm >= c.OuterHeightMm / 2))
            return Reject(GeometryDiagnosticCodes.NonPositiveFlatLength, "Require 0 < Cx < B/2 and 0 < Cy < H/2.");

        int n = vertices.Length;
        var normals = new Point[n];
        var lengths = new double[n];
        for (int i = 0; i < n; ++i)
        {
            Point edge = vertices[(i + 1) % n] - vertices[i];
            lengths[i] = double.Hypot(edge.X, edge.Z);
            if (!double.IsFinite(lengths[i]) || lengths[i] <= GeometryDiagnosticCodes.GeometricToleranceMm)
                return Reject(GeometryDiagnosticCodes.NonPositiveFlatLength, $"Outer edge {i + 1} is degenerate.");
            normals[i] = new Point(edge.Z / lengths[i], -edge.X / lengths[i]);
        }

        var centers = new Point[n];
        var turns = new double[n];
        var trims = new double[n];
        for (int i = 0; i < n; ++i)
        {
            Point a = normals[(i + n - 1) % n];
            Point b = normals[i];
            if (!(a.Cross(b) > 0 && 1 + a.Dot(b) > 0))
                return Reject(GeometryDiagnosticCodes.NonPositiveFlatLength, "The polygon must be strictly convex.");

            // Intersection of adjacent inward offsets: both unit normals project
            // the displacement onto -d. For sharp edges d = t/2 gives the miter;
            // d = Ro gives the common center of the three concentric arcs.
            double factor = 1 / (1 + a.Dot(b));
            centers[i] = vertices[i] - (a + b) * (p.SetbackMm * factor);
            turns[i] = Math.Atan2(a.Cross(b), a.Dot(b));
            trims[i] = a.Cross(b) * factor; // tan(turn/2)
        }

        var counts = new RegionCounts(p, diagnostics);
        var flats = new int[n];
        var arcs = new int[n];
        long total = 0;
        for (int i = 0; i < n; ++i)
        {
            int j = (i + 1) % n;
            double trim = trims[i] + trims[j];
            double flatLength = lengths[i] - p.SetbackMm * trim;
            if (!corner.HasRoundedCorners && lengths[i] - p.ThicknessMm * trim <= GeometryDiagnosticCodes.GeometricToleranceMm)
                return Reject(GeometryDiagnosticCodes.InvalidWallThickness, $"Inner face {i + 1} vanishes at this thickness.");

            flats[i] = counts.Flat($"flat-{i + 1}", flatLength);
            arcs[i] = counts.Corner($"corner-{i + 1}", corner, turns[j]);
            total += (long)flats[i] + arcs[i];
        }

        counts.ValidateKeys();
        if (HasErrors(diagnostics))
            return FailedPreset(p.TemplateVersion, diagnostics);
        if (total > CustomPlateMesher.MaximumMeshStrips)
            return Reject(CustomPlateMesher.MeshBudgetExceeded, $"Mesh exceeds {CustomPlateMesher.MaximumMeshStrips} strips.");
        if (!double.IsFinite(p.AnalyticAreaMm2) || p.AnalyticAreaMm2 <= 0)
            return Reject(GeometryDiagnosticCodes.InvalidWallThickness, "Wall area must be finite and positive.");

        double rm = corner.MidlineRadiusMm;
        var acc = new PolylineMeshAccumulator(p.ThicknessMm, p.MaterialId);
        Point start = centers[0] + normals[0] * rm;
        acc.StartAt(start.X, start.Z);
        for (int i = 0; i < n; ++i)
        {
            token.ThrowIfCancellationRequested();
            int j = (i + 1) % n;
            Point end = centers[j] + normals[i] * rm;
            acc.AddLinearSegment(end.X, end.Z, flats[i], $"flat-{i + 1}", SectionRegionKind.Flat,
                closeToFirstNode: j == 0 && !corner.HasRoundedCorners);
            if (corner.HasRoundedCorners)
            {
                double angle = Math.Atan2(normals[i].Z, normals[i].X);
                Point next = centers[j] + normals[j] * rm;
                acc.AddArcSegment(centers[j].X, centers[j].Z, rm, angle, angle + turns[j],
                    next.X, next.Z, arcs[i], $"corner-{i + 1}", SectionRegionKind.Corner, closeToFirstNode: j == 0);
            }
        }

        var (sin, cos) = double.SinCosPi((p.RotationDegrees % 360) / 180);
        var nodes = acc.BuildNodes().Select(v => new SectionNode(v.Id,
            cos * v.XMm - sin * v.ZMm, sin * v.XMm + cos * v.ZMm, v.DofFlags)).ToArray();
        return new GeneratedPresetMesh(SectionTopologyKind.ClosedSingleLoop,
            nodes, acc.BuildStrips(), p.TemplateVersion, diagnostics.AsReadOnly());
    }
}
