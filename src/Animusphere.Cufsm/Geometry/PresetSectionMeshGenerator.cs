using System.Globalization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;

namespace Animusphere.Cufsm.Geometry;

internal static partial class PresetSectionMeshGenerator
{
    internal sealed record GeneratedPresetMesh(
        SectionTopologyKind TopologyKind,
        IReadOnlyList<SectionNode> Nodes,
        IReadOnlyList<SectionStrip> Strips,
        string TemplateVersion,
        IReadOnlyList<Diagnostic> Diagnostics);

    public static GeneratedPresetMesh Generate(
        PresetSectionParameters parameters,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        cancellationToken.ThrowIfCancellationRequested();

        return parameters switch
        {
            ChannelSectionParameters channel => GenerateChannel(channel, cancellationToken),
            LippedChannelSectionParameters lippedChannel => GenerateLippedChannel(lippedChannel, cancellationToken),
            OctagonalTubeSectionParameters octagon => GenerateOctagon(octagon, cancellationToken),
            RectangularTubeSectionParameters rectTube => GenerateClosedTube(
                outerWidthMm: rectTube.OuterWidthMm,
                outerHeightMm: rectTube.OuterHeightMm,
                parameters: rectTube,
                cornerRadiusMm: rectTube.CornerRadiusMm,
                cornerRadiusBasis: rectTube.CornerRadiusBasis,
                cancellationToken: cancellationToken),
            RoundedCornerSquareTubeParameters roundedSquare => GenerateClosedTube(
                outerWidthMm: roundedSquare.OuterSideLengthMm,
                outerHeightMm: roundedSquare.OuterSideLengthMm,
                parameters: roundedSquare,
                cornerRadiusMm: roundedSquare.CornerRadiusMm,
                cornerRadiusBasis: roundedSquare.CornerRadiusBasis,
                cancellationToken: cancellationToken),
            _ => new GeneratedPresetMesh(
                SectionTopologyKind.Unknown,
                [],
                [],
                parameters.TemplateVersion,
                [
                    Diagnostic.Create(
                        GeometryDiagnosticCodes.UnsupportedPresetKind,
                        DiagnosticSeverity.Error,
                        AnalysisStage.Geometry,
                        $"Unsupported preset parameter type '{parameters.GetType().Name}' (PresetKind={parameters.PresetKind}).")
                ])
        };
    }

    private static GeneratedPresetMesh GenerateChannel(
        ChannelSectionParameters p,
        CancellationToken cancellationToken)
    {
        var diagnostics = new List<Diagnostic>();
        double h = p.OuterDepthMm;
        double b = p.OuterFlangeWidthMm;
        double t = p.ThicknessMm;

        if (t >= (0.5 * h) - GeometryDiagnosticCodes.GeometricToleranceMm)
        {
            diagnostics.Add(Diagnostic.Create(
                GeometryDiagnosticCodes.InvalidWallThickness,
                DiagnosticSeverity.Error,
                AnalysisStage.Geometry,
                $"Channel wall thickness ({t} mm) must be strictly less than half of outer depth ({h} mm).",
                numericValue: t,
                unit: CanonicalUnits.Length));
        }

        if (t >= b - GeometryDiagnosticCodes.GeometricToleranceMm)
        {
            diagnostics.Add(Diagnostic.Create(
                GeometryDiagnosticCodes.InvalidWallThickness,
                DiagnosticSeverity.Error,
                AnalysisStage.Geometry,
                $"Channel wall thickness ({t} mm) must be strictly less than outer flange width ({b} mm).",
                numericValue: t,
                unit: CanonicalUnits.Length));
        }

        CornerRadiusResolution corner = ResolveCornerRadius(
            p.OuterCornerRadiusMm,
            CornerRadiusBasis.OuterRadius,
            t,
            p.CornerSubdivisions,
            diagnostics);

        double hm = h - t;
        double bm = b - (0.5 * t);
        double halfHm = 0.5 * hm;

        double webFlat = corner.HasRoundedCorners ? hm - (2.0 * corner.MidlineRadiusMm) : hm;
        double flangeFlat = corner.HasRoundedCorners ? bm - corner.MidlineRadiusMm : bm;

        var counts = new RegionCounts(p, diagnostics);
        int flangeBottomCount = counts.Flat("flange-bottom", flangeFlat);
        int webCount = counts.Flat("web", webFlat);
        int flangeTopCount = counts.Flat("flange-top", flangeFlat);
        int cornerBottomWebCount = counts.Corner("corner-bottom-web", corner);
        int cornerTopWebCount = counts.Corner("corner-top-web", corner);
        counts.ValidateKeys();

        if (HasErrors(diagnostics))
        {
            return FailedPreset(p.TemplateVersion, diagnostics);
        }

        cancellationToken.ThrowIfCancellationRequested();

        var acc = new PolylineMeshAccumulator(t, p.MaterialId);
        acc.StartAt(bm, -halfHm);

        if (!corner.HasRoundedCorners)
        {
            acc.AddLinearSegment(0.0, -halfHm, flangeBottomCount, "flange-bottom", SectionRegionKind.Flange, closeToFirstNode: false);
            acc.AddLinearSegment(0.0, halfHm, webCount, "web", SectionRegionKind.Web, closeToFirstNode: false);
            acc.AddLinearSegment(bm, halfHm, flangeTopCount, "flange-top", SectionRegionKind.Flange, closeToFirstNode: false);
        }
        else
        {
            double rm = corner.MidlineRadiusMm;
            double webBottomZ = -halfHm + rm;
            double webTopZ = halfHm - rm;

            acc.AddLinearSegment(rm, -halfHm, flangeBottomCount, "flange-bottom", SectionRegionKind.Flange, closeToFirstNode: false);
            acc.AddArcSegment(
                centerX: rm,
                centerZ: webBottomZ,
                radiusMm: rm,
                startAngleRad: -0.5 * Math.PI,
                endAngleRad: -Math.PI,
                exactEndX: 0.0,
                exactEndZ: webBottomZ,
                subdivisions: cornerBottomWebCount,
                regionId: "corner-bottom-web",
                regionKind: SectionRegionKind.Corner,
                closeToFirstNode: false);
            acc.AddLinearSegment(0.0, webTopZ, webCount, "web", SectionRegionKind.Web, closeToFirstNode: false);
            acc.AddArcSegment(
                centerX: rm,
                centerZ: webTopZ,
                radiusMm: rm,
                startAngleRad: Math.PI,
                endAngleRad: 0.5 * Math.PI,
                exactEndX: rm,
                exactEndZ: halfHm,
                subdivisions: cornerTopWebCount,
                regionId: "corner-top-web",
                regionKind: SectionRegionKind.Corner,
                closeToFirstNode: false);
            acc.AddLinearSegment(bm, halfHm, flangeTopCount, "flange-top", SectionRegionKind.Flange, closeToFirstNode: false);
        }

        return new GeneratedPresetMesh(
            SectionTopologyKind.Open,
            acc.BuildNodes(),
            acc.BuildStrips(),
            p.TemplateVersion,
            Array.AsReadOnly(diagnostics.ToArray()));
    }

    private static GeneratedPresetMesh GenerateLippedChannel(
        LippedChannelSectionParameters p,
        CancellationToken cancellationToken)
    {
        var diagnostics = new List<Diagnostic>();
        double h = p.OuterDepthMm;
        double b = p.OuterFlangeWidthMm;
        double d = p.OuterLipLengthMm;
        double t = p.ThicknessMm;

        if (t >= (0.5 * h) - GeometryDiagnosticCodes.GeometricToleranceMm)
        {
            diagnostics.Add(Diagnostic.Create(
                GeometryDiagnosticCodes.InvalidWallThickness,
                DiagnosticSeverity.Error,
                AnalysisStage.Geometry,
                $"Lipped channel wall thickness ({t} mm) must be strictly less than half of outer depth ({h} mm).",
                numericValue: t,
                unit: CanonicalUnits.Length));
        }

        if (t >= (0.5 * b) - GeometryDiagnosticCodes.GeometricToleranceMm)
        {
            diagnostics.Add(Diagnostic.Create(
                GeometryDiagnosticCodes.InvalidWallThickness,
                DiagnosticSeverity.Error,
                AnalysisStage.Geometry,
                $"Lipped channel wall thickness ({t} mm) must be strictly less than half of outer flange width ({b} mm).",
                numericValue: t,
                unit: CanonicalUnits.Length));
        }

        if (d <= t + GeometryDiagnosticCodes.GeometricToleranceMm)
        {
            diagnostics.Add(Diagnostic.Create(
                GeometryDiagnosticCodes.InvalidLipLength,
                DiagnosticSeverity.Error,
                AnalysisStage.Geometry,
                $"Lipped channel outer lip length ({d} mm) must be strictly greater than wall thickness ({t} mm).",
                numericValue: d,
                unit: CanonicalUnits.Length));
        }

        if ((2.0 * d) >= h - GeometryDiagnosticCodes.GeometricToleranceMm)
        {
            diagnostics.Add(Diagnostic.Create(
                GeometryDiagnosticCodes.LipInterference,
                DiagnosticSeverity.Error,
                AnalysisStage.Geometry,
                $"Lipped channel opposing lips touch or intersect: 2 * D ({2.0 * d} mm) >= H ({h} mm).",
                numericValue: h - (2.0 * d),
                unit: CanonicalUnits.Length));
        }

        CornerRadiusResolution corner = ResolveCornerRadius(
            p.OuterCornerRadiusMm,
            CornerRadiusBasis.OuterRadius,
            t,
            p.CornerSubdivisions,
            diagnostics);

        double hm = h - t;
        double bm = b - t;
        double dm = d - (0.5 * t);
        double halfHm = 0.5 * hm;

        double webFlat = corner.HasRoundedCorners ? hm - (2.0 * corner.MidlineRadiusMm) : hm;
        double flangeFlat = corner.HasRoundedCorners ? bm - (2.0 * corner.MidlineRadiusMm) : bm;
        double lipFlat = corner.HasRoundedCorners ? dm - corner.MidlineRadiusMm : dm;

        var counts = new RegionCounts(p, diagnostics);
        int lipBottomCount = counts.Flat("lip-bottom", lipFlat);
        int flangeBottomCount = counts.Flat("flange-bottom", flangeFlat);
        int webCount = counts.Flat("web", webFlat);
        int flangeTopCount = counts.Flat("flange-top", flangeFlat);
        int lipTopCount = counts.Flat("lip-top", lipFlat);
        int cornerBottomLipCount = counts.Corner("corner-bottom-lip", corner);
        int cornerBottomWebCount = counts.Corner("corner-bottom-web", corner);
        int cornerTopWebCount = counts.Corner("corner-top-web", corner);
        int cornerTopLipCount = counts.Corner("corner-top-lip", corner);
        counts.ValidateKeys();

        if (HasErrors(diagnostics))
        {
            return FailedPreset(p.TemplateVersion, diagnostics);
        }

        cancellationToken.ThrowIfCancellationRequested();

        var acc = new PolylineMeshAccumulator(t, p.MaterialId);
        double bottomLipTipZ = -halfHm + dm;
        double topLipTipZ = halfHm - dm;

        acc.StartAt(bm, bottomLipTipZ);

        if (!corner.HasRoundedCorners)
        {
            acc.AddLinearSegment(bm, -halfHm, lipBottomCount, "lip-bottom", SectionRegionKind.Lip, closeToFirstNode: false);
            acc.AddLinearSegment(0.0, -halfHm, flangeBottomCount, "flange-bottom", SectionRegionKind.Flange, closeToFirstNode: false);
            acc.AddLinearSegment(0.0, halfHm, webCount, "web", SectionRegionKind.Web, closeToFirstNode: false);
            acc.AddLinearSegment(bm, halfHm, flangeTopCount, "flange-top", SectionRegionKind.Flange, closeToFirstNode: false);
            acc.AddLinearSegment(bm, topLipTipZ, lipTopCount, "lip-top", SectionRegionKind.Lip, closeToFirstNode: false);
        }
        else
        {
            double rm = corner.MidlineRadiusMm;
            double bottomCornerCenterZ = -halfHm + rm;
            double topCornerCenterZ = halfHm - rm;
            double rightCornerCenterX = bm - rm;

            acc.AddLinearSegment(bm, bottomCornerCenterZ, lipBottomCount, "lip-bottom", SectionRegionKind.Lip, closeToFirstNode: false);
            acc.AddArcSegment(
                centerX: rightCornerCenterX,
                centerZ: bottomCornerCenterZ,
                radiusMm: rm,
                startAngleRad: 0.0,
                endAngleRad: -0.5 * Math.PI,
                exactEndX: rightCornerCenterX,
                exactEndZ: -halfHm,
                subdivisions: cornerBottomLipCount,
                regionId: "corner-bottom-lip",
                regionKind: SectionRegionKind.Corner,
                closeToFirstNode: false);
            acc.AddLinearSegment(rm, -halfHm, flangeBottomCount, "flange-bottom", SectionRegionKind.Flange, closeToFirstNode: false);
            acc.AddArcSegment(
                centerX: rm,
                centerZ: bottomCornerCenterZ,
                radiusMm: rm,
                startAngleRad: -0.5 * Math.PI,
                endAngleRad: -Math.PI,
                exactEndX: 0.0,
                exactEndZ: bottomCornerCenterZ,
                subdivisions: cornerBottomWebCount,
                regionId: "corner-bottom-web",
                regionKind: SectionRegionKind.Corner,
                closeToFirstNode: false);
            acc.AddLinearSegment(0.0, topCornerCenterZ, webCount, "web", SectionRegionKind.Web, closeToFirstNode: false);
            acc.AddArcSegment(
                centerX: rm,
                centerZ: topCornerCenterZ,
                radiusMm: rm,
                startAngleRad: Math.PI,
                endAngleRad: 0.5 * Math.PI,
                exactEndX: rm,
                exactEndZ: halfHm,
                subdivisions: cornerTopWebCount,
                regionId: "corner-top-web",
                regionKind: SectionRegionKind.Corner,
                closeToFirstNode: false);
            acc.AddLinearSegment(rightCornerCenterX, halfHm, flangeTopCount, "flange-top", SectionRegionKind.Flange, closeToFirstNode: false);
            acc.AddArcSegment(
                centerX: rightCornerCenterX,
                centerZ: topCornerCenterZ,
                radiusMm: rm,
                startAngleRad: 0.5 * Math.PI,
                endAngleRad: 0.0,
                exactEndX: bm,
                exactEndZ: topCornerCenterZ,
                subdivisions: cornerTopLipCount,
                regionId: "corner-top-lip",
                regionKind: SectionRegionKind.Corner,
                closeToFirstNode: false);
            acc.AddLinearSegment(bm, topLipTipZ, lipTopCount, "lip-top", SectionRegionKind.Lip, closeToFirstNode: false);
        }

        return new GeneratedPresetMesh(
            SectionTopologyKind.Open,
            acc.BuildNodes(),
            acc.BuildStrips(),
            p.TemplateVersion,
            Array.AsReadOnly(diagnostics.ToArray()));
    }

    private static GeneratedPresetMesh GenerateClosedTube(
        double outerWidthMm,
        double outerHeightMm,
        PresetSectionParameters parameters,
        double cornerRadiusMm,
        CornerRadiusBasis cornerRadiusBasis,
        CancellationToken cancellationToken)
    {
        var diagnostics = new List<Diagnostic>();
        double b = outerWidthMm;
        double h = outerHeightMm;
        double t = parameters.ThicknessMm;

        if (t >= (0.5 * b) - GeometryDiagnosticCodes.GeometricToleranceMm)
        {
            diagnostics.Add(Diagnostic.Create(
                GeometryDiagnosticCodes.InvalidWallThickness,
                DiagnosticSeverity.Error,
                AnalysisStage.Geometry,
                $"Tube wall thickness ({t} mm) must be strictly less than half of outer width ({b} mm).",
                numericValue: t,
                unit: CanonicalUnits.Length));
        }

        if (t >= (0.5 * h) - GeometryDiagnosticCodes.GeometricToleranceMm)
        {
            diagnostics.Add(Diagnostic.Create(
                GeometryDiagnosticCodes.InvalidWallThickness,
                DiagnosticSeverity.Error,
                AnalysisStage.Geometry,
                $"Tube wall thickness ({t} mm) must be strictly less than half of outer height ({h} mm).",
                numericValue: t,
                unit: CanonicalUnits.Length));
        }

        CornerRadiusResolution corner = ResolveCornerRadius(
            cornerRadiusMm,
            cornerRadiusBasis,
            t,
            parameters.CornerSubdivisions,
            diagnostics);

        double bm = b - t;
        double hm = h - t;
        double hx = 0.5 * bm;
        double hz = 0.5 * hm;

        double flatX = corner.HasRoundedCorners ? bm - (2.0 * corner.MidlineRadiusMm) : bm;
        double flatZ = corner.HasRoundedCorners ? hm - (2.0 * corner.MidlineRadiusMm) : hm;

        var counts = new RegionCounts(parameters, diagnostics);
        int flatBottomCount = counts.Flat("flat-bottom", flatX);
        int flatRightCount = counts.Flat("flat-right", flatZ);
        int flatTopCount = counts.Flat("flat-top", flatX);
        int flatLeftCount = counts.Flat("flat-left", flatZ);
        int cornerBottomRightCount = counts.Corner("corner-bottom-right", corner);
        int cornerTopRightCount = counts.Corner("corner-top-right", corner);
        int cornerTopLeftCount = counts.Corner("corner-top-left", corner);
        int cornerBottomLeftCount = counts.Corner("corner-bottom-left", corner);
        counts.ValidateKeys();

        if (HasErrors(diagnostics))
        {
            return FailedPreset(parameters.TemplateVersion, diagnostics);
        }

        cancellationToken.ThrowIfCancellationRequested();

        var acc = new PolylineMeshAccumulator(t, parameters.MaterialId);

        if (!corner.HasRoundedCorners)
        {
            acc.StartAt(-hx, -hz);
            acc.AddLinearSegment(hx, -hz, flatBottomCount, "flat-bottom", SectionRegionKind.Flat, closeToFirstNode: false);
            acc.AddLinearSegment(hx, hz, flatRightCount, "flat-right", SectionRegionKind.Flat, closeToFirstNode: false);
            acc.AddLinearSegment(-hx, hz, flatTopCount, "flat-top", SectionRegionKind.Flat, closeToFirstNode: false);
            acc.AddLinearSegment(-hx, -hz, flatLeftCount, "flat-left", SectionRegionKind.Flat, closeToFirstNode: true);
        }
        else
        {
            double rm = corner.MidlineRadiusMm;
            double cx = hx - rm;
            double cz = hz - rm;

            // Traverse closed single loop counter-clockwise (CCW) starting at bottom-left flat tangent (-cx, -hz).
            acc.StartAt(-cx, -hz);
            acc.AddLinearSegment(cx, -hz, flatBottomCount, "flat-bottom", SectionRegionKind.Flat, closeToFirstNode: false);
            acc.AddArcSegment(
                centerX: cx,
                centerZ: -cz,
                radiusMm: rm,
                startAngleRad: -0.5 * Math.PI,
                endAngleRad: 0.0,
                exactEndX: hx,
                exactEndZ: -cz,
                subdivisions: cornerBottomRightCount,
                regionId: "corner-bottom-right",
                regionKind: SectionRegionKind.Corner,
                closeToFirstNode: false);
            acc.AddLinearSegment(hx, cz, flatRightCount, "flat-right", SectionRegionKind.Flat, closeToFirstNode: false);
            acc.AddArcSegment(
                centerX: cx,
                centerZ: cz,
                radiusMm: rm,
                startAngleRad: 0.0,
                endAngleRad: 0.5 * Math.PI,
                exactEndX: cx,
                exactEndZ: hz,
                subdivisions: cornerTopRightCount,
                regionId: "corner-top-right",
                regionKind: SectionRegionKind.Corner,
                closeToFirstNode: false);
            acc.AddLinearSegment(-cx, hz, flatTopCount, "flat-top", SectionRegionKind.Flat, closeToFirstNode: false);
            acc.AddArcSegment(
                centerX: -cx,
                centerZ: cz,
                radiusMm: rm,
                startAngleRad: 0.5 * Math.PI,
                endAngleRad: Math.PI,
                exactEndX: -hx,
                exactEndZ: cz,
                subdivisions: cornerTopLeftCount,
                regionId: "corner-top-left",
                regionKind: SectionRegionKind.Corner,
                closeToFirstNode: false);
            acc.AddLinearSegment(-hx, -cz, flatLeftCount, "flat-left", SectionRegionKind.Flat, closeToFirstNode: false);
            acc.AddArcSegment(
                centerX: -cx,
                centerZ: -cz,
                radiusMm: rm,
                startAngleRad: Math.PI,
                endAngleRad: 1.5 * Math.PI,
                exactEndX: -cx,
                exactEndZ: -hz,
                subdivisions: cornerBottomLeftCount,
                regionId: "corner-bottom-left",
                regionKind: SectionRegionKind.Corner,
                closeToFirstNode: true);
        }

        return new GeneratedPresetMesh(
            SectionTopologyKind.ClosedSingleLoop,
            acc.BuildNodes(),
            acc.BuildStrips(),
            parameters.TemplateVersion,
            Array.AsReadOnly(diagnostics.ToArray()));
    }

    private readonly record struct CornerRadiusResolution(
        bool HasRoundedCorners,
        double OuterRadiusMm,
        double MidlineRadiusMm,
        double InnerRadiusMm);

    private static CornerRadiusResolution ResolveCornerRadius(
        double cornerRadiusMm,
        CornerRadiusBasis basis,
        double thicknessMm,
        int cornerSubdivisions,
        List<Diagnostic> diagnostics)
    {
        if (!Enum.IsDefined(basis))
        {
            diagnostics.Add(Diagnostic.Create(
                GeometryDiagnosticCodes.InvalidCornerRadiusBasis,
                DiagnosticSeverity.Error,
                AnalysisStage.Geometry,
                $"Unsupported corner radius basis '{basis}'."));
            return new CornerRadiusResolution(false, 0.0, 0.0, 0.0);
        }

        if (cornerRadiusMm == 0.0)
        {
            if (cornerSubdivisions > 0)
            {
                diagnostics.Add(Diagnostic.Create(
                    GeometryDiagnosticCodes.CornerSubdivisionsIgnoredForSharpCorner,
                    DiagnosticSeverity.Warning,
                    AnalysisStage.Geometry,
                    $"CornerSubdivisions={cornerSubdivisions} was specified with CornerRadiusMm=0; sharp corners produce no corner arc strips.",
                    numericValue: cornerSubdivisions,
                    unit: CanonicalUnits.Dimensionless));
            }

            return new CornerRadiusResolution(false, 0.0, 0.0, 0.0);
        }

        double outerRadius = basis == CornerRadiusBasis.OuterRadius
            ? cornerRadiusMm
            : cornerRadiusMm + (0.5 * thicknessMm);
        double midlineRadius = basis == CornerRadiusBasis.OuterRadius
            ? cornerRadiusMm - (0.5 * thicknessMm)
            : cornerRadiusMm;
        double innerRadius = outerRadius - thicknessMm;

        if (midlineRadius <= GeometryDiagnosticCodes.GeometricToleranceMm)
        {
            diagnostics.Add(Diagnostic.Create(
                GeometryDiagnosticCodes.InvalidMidlineCornerRadius,
                DiagnosticSeverity.Error,
                AnalysisStage.Geometry,
                $"Derived midline corner radius ({midlineRadius.ToString("G12", CultureInfo.InvariantCulture)} mm) must be strictly positive (radius={cornerRadiusMm} mm, basis={basis}, t={thicknessMm} mm).",
                numericValue: midlineRadius,
                unit: CanonicalUnits.Length));
        }

        if (innerRadius <= GeometryDiagnosticCodes.GeometricToleranceMm)
        {
            diagnostics.Add(Diagnostic.Create(
                GeometryDiagnosticCodes.InvalidInnerCornerRadius,
                DiagnosticSeverity.Error,
                AnalysisStage.Geometry,
                $"Derived inner corner radius ({innerRadius.ToString("G12", CultureInfo.InvariantCulture)} mm) must be strictly positive for concentric rounded corners (outerRadius={outerRadius.ToString("G12", CultureInfo.InvariantCulture)} mm, t={thicknessMm} mm).",
                numericValue: innerRadius,
                unit: CanonicalUnits.Length));
        }

        return new CornerRadiusResolution(true, outerRadius, midlineRadius, innerRadius);
    }

    private sealed class RegionCounts(PresetSectionParameters parameters, List<Diagnostic> diagnostics)
    {
        private readonly HashSet<string> _regions = new(StringComparer.Ordinal);

        public int Flat(string id, double length)
        {
            int count = Resolve(id, parameters.StraightSubdivisions, "GEOM_INVALID_REGION_SUBDIVISIONS");
            if (count > 0)
                ValidateFlatLength(id, length, count, diagnostics);
            return count;
        }

        public int Corner(string id, CornerRadiusResolution corner, double sweepRad = Math.PI / 2)
        {
            if (!corner.HasRoundedCorners)
            {
                // A local arc count can remain in the editor while toggling Ro to zero.
                if (parameters is OctagonalTubeSectionParameters)
                    _regions.Add(id);
                return 0;
            }

            int count = Resolve(id, parameters.CornerSubdivisions, GeometryDiagnosticCodes.CornerSubdivisionsRequired);
            if (count > 0 && corner.MidlineRadiusMm > GeometryDiagnosticCodes.GeometricToleranceMm)
            {
                double chord = 2 * corner.MidlineRadiusMm * Math.Sin(sweepRad / (2.0 * count));
                if (chord <= GeometryDiagnosticCodes.MinimumStripLengthMm)
                    diagnostics.Add(Diagnostic.Create(GeometryDiagnosticCodes.StripTooShort, DiagnosticSeverity.Error,
                        AnalysisStage.Geometry, $"Corner '{id}' chord is too short.", entityId: id,
                        numericValue: chord, unit: CanonicalUnits.Length));
            }
            return count;
        }

        private int Resolve(string id, int fallback, string diagnosticCode)
        {
            _regions.Add(id);
            int count = parameters.RegionSubdivisions?.GetValueOrDefault(id, fallback) ?? fallback;
            if (count < 1)
                diagnostics.Add(Diagnostic.Create(
                    diagnosticCode,
                    DiagnosticSeverity.Error, AnalysisStage.Geometry,
                    $"Region '{id}' requires at least one subdivision.", entityId: id, numericValue: count));
            return count;
        }

        public void ValidateKeys()
        {
            if (parameters.RegionSubdivisions is null)
                return;
            foreach (string id in parameters.RegionSubdivisions.Keys)
                if (!_regions.Contains(id))
                    diagnostics.Add(Diagnostic.Create("GEOM_UNKNOWN_PRESET_REGION", DiagnosticSeverity.Error,
                        AnalysisStage.Geometry, $"Unknown region '{id}' for this geometry.", entityId: id));
        }
    }

    private static void ValidateFlatLength(
        string regionName,
        double flatLengthMm,
        int straightSubdivisions,
        List<Diagnostic> diagnostics)
    {
        if (flatLengthMm <= GeometryDiagnosticCodes.GeometricToleranceMm)
        {
            diagnostics.Add(Diagnostic.Create(
                GeometryDiagnosticCodes.NonPositiveFlatLength,
                DiagnosticSeverity.Error,
                AnalysisStage.Geometry,
                $"Flat segment '{regionName}' has non-positive midline length ({flatLengthMm.ToString("G12", CultureInfo.InvariantCulture)} mm); reduce corner radius or thickness.",
                entityId: regionName,
                numericValue: flatLengthMm,
                unit: CanonicalUnits.Length));
            return;
        }

        double stripLength = flatLengthMm / straightSubdivisions;
        if (stripLength <= GeometryDiagnosticCodes.MinimumStripLengthMm)
        {
            diagnostics.Add(Diagnostic.Create(
                GeometryDiagnosticCodes.StripTooShort,
                DiagnosticSeverity.Error,
                AnalysisStage.Geometry,
                $"Flat segment '{regionName}' subdivision length ({stripLength:E3} mm) does not exceed minimum strip length ({GeometryDiagnosticCodes.MinimumStripLengthMm:E3} mm).",
                entityId: regionName,
                numericValue: stripLength,
                unit: CanonicalUnits.Length));
        }
    }

    private static bool HasErrors(List<Diagnostic> diagnostics)
        => diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error);

    private static GeneratedPresetMesh FailedPreset(string templateVersion, List<Diagnostic> diagnostics)
        => new(SectionTopologyKind.Unknown, [], [], templateVersion, Array.AsReadOnly(diagnostics.ToArray()));

    private sealed class PolylineMeshAccumulator
    {
        private readonly double _thicknessMm;
        private readonly string _materialId;
        private readonly List<SectionNode> _nodes = new();
        private readonly List<SectionStrip> _strips = new();
        private int _currentNodeId;
        private double _currentX;
        private double _currentZ;
        private int _nextNodeId = 1;
        private int _nextStripId = 1;

        public PolylineMeshAccumulator(double thicknessMm, string materialId)
        {
            _thicknessMm = thicknessMm;
            _materialId = materialId;
        }

        public void StartAt(double xMm, double zMm)
        {
            double nx = NormalizeZero(xMm);
            double nz = NormalizeZero(zMm);
            var first = new SectionNode(_nextNodeId++, nx, nz);
            _nodes.Add(first);
            _currentNodeId = first.Id;
            _currentX = nx;
            _currentZ = nz;
        }

        public void AddLinearSegment(
            double endXMm,
            double endZMm,
            int subdivisions,
            string regionId,
            SectionRegionKind regionKind,
            bool closeToFirstNode)
        {
            double startX = _currentX;
            double startZ = _currentZ;
            double targetX = NormalizeZero(endXMm);
            double targetZ = NormalizeZero(endZMm);

            for (int k = 1; k <= subdivisions; k++)
            {
                int nextNodeId;
                double nextX;
                double nextZ;

                if (k == subdivisions && closeToFirstNode)
                {
                    nextNodeId = _nodes[0].Id;
                    nextX = _nodes[0].XMm;
                    nextZ = _nodes[0].ZMm;
                }
                else
                {
                    if (k == subdivisions)
                    {
                        nextX = targetX;
                        nextZ = targetZ;
                    }
                    else
                    {
                        double alpha = (double)k / subdivisions;
                        nextX = NormalizeZero(startX + ((targetX - startX) * alpha));
                        nextZ = NormalizeZero(startZ + ((targetZ - startZ) * alpha));
                    }

                    var node = new SectionNode(_nextNodeId++, nextX, nextZ);
                    _nodes.Add(node);
                    nextNodeId = node.Id;
                }

                _strips.Add(new SectionStrip(
                    id: _nextStripId++,
                    startNodeId: _currentNodeId,
                    endNodeId: nextNodeId,
                    thicknessMm: _thicknessMm,
                    materialId: _materialId,
                    regionId: regionId,
                    regionKind: regionKind));

                _currentNodeId = nextNodeId;
                _currentX = nextX;
                _currentZ = nextZ;
            }
        }

        public void AddArcSegment(
            double centerX,
            double centerZ,
            double radiusMm,
            double startAngleRad,
            double endAngleRad,
            double exactEndX,
            double exactEndZ,
            int subdivisions,
            string regionId,
            SectionRegionKind regionKind,
            bool closeToFirstNode)
        {
            double sweep = endAngleRad - startAngleRad;
            double targetX = NormalizeZero(exactEndX);
            double targetZ = NormalizeZero(exactEndZ);

            for (int k = 1; k <= subdivisions; k++)
            {
                int nextNodeId;
                double nextX;
                double nextZ;

                if (k == subdivisions && closeToFirstNode)
                {
                    nextNodeId = _nodes[0].Id;
                    nextX = _nodes[0].XMm;
                    nextZ = _nodes[0].ZMm;
                }
                else
                {
                    if (k == subdivisions)
                    {
                        nextX = targetX;
                        nextZ = targetZ;
                    }
                    else
                    {
                        double theta = startAngleRad + (sweep * ((double)k / subdivisions));
                        nextX = NormalizeZero(centerX + (radiusMm * Math.Cos(theta)));
                        nextZ = NormalizeZero(centerZ + (radiusMm * Math.Sin(theta)));
                    }

                    var node = new SectionNode(_nextNodeId++, nextX, nextZ);
                    _nodes.Add(node);
                    nextNodeId = node.Id;
                }

                _strips.Add(new SectionStrip(
                    id: _nextStripId++,
                    startNodeId: _currentNodeId,
                    endNodeId: nextNodeId,
                    thicknessMm: _thicknessMm,
                    materialId: _materialId,
                    regionId: regionId,
                    regionKind: regionKind));

                _currentNodeId = nextNodeId;
                _currentX = nextX;
                _currentZ = nextZ;
            }
        }

        public IReadOnlyList<SectionNode> BuildNodes() => Array.AsReadOnly(_nodes.ToArray());

        public IReadOnlyList<SectionStrip> BuildStrips() => Array.AsReadOnly(_strips.ToArray());

        private static double NormalizeZero(double value) => value == 0.0 ? 0.0 : value;
    }
}
