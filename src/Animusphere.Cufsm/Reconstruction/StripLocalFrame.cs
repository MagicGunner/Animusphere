using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;

namespace Animusphere.Cufsm.Reconstruction;

/// <summary>
/// Strip local coordinate frame and transverse shape function kinematics matching upstream
/// <c>analysis/elemprop.m</c>, <c>analysis/trans.m</c>, <c>analysis/shapef.m</c>, and
/// <c>plotters/dispshp2.m</c> lines 108-150 (cufsm-git @ ab449cef8d05bb489df591d2e5b4e74571a793f5).
/// <para>
/// For a directed strip from start node (x1, z1) to end node (x2, z2) with width b = hypot(x2-x1, z2-z1),
/// cos(alpha) = (x2-x1)/b, sin(alpha) = (z2-z1)/b:
/// <list type="bullet">
/// <item><description>Local tangent axis e_s = (cos(alpha), 0, sin(alpha)).</description></item>
/// <item><description>Local normal axis e_w = (-sin(alpha), 0, cos(alpha)).</description></item>
/// <item><description>u(eta) and v(eta) use linear interpolation in eta = s/b in [0, 1].</description></item>
/// <item><description>w(eta) uses cubic Hermite interpolation with positive R equal to positive local slope dw/ds.</description></item>
/// </list>
/// </para>
/// </summary>
public readonly record struct StripLocalFrame
{
    public StripLocalFrame(
        int stripIndex,
        int stripId,
        int startNodeIndex,
        int endNodeIndex,
        double startXMm,
        double startZMm,
        double endXMm,
        double endZMm,
        string regionId,
        SectionRegionKind regionKind)
    {
        double dx = endXMm - startXMm;
        double dz = endZMm - startZMm;
        double widthMm = double.Hypot(dx, dz);
        if (!double.IsFinite(widthMm) || widthMm <= SectionMesh.MinimumStripLengthMm)
        {
            throw new ArgumentException($"Strip '{stripId}' has degenerate or non-finite width.", nameof(stripId));
        }

        StripIndex = stripIndex;
        StripId = stripId;
        StartNodeIndex = startNodeIndex;
        EndNodeIndex = endNodeIndex;
        StartXMm = startXMm;
        StartZMm = startZMm;
        EndXMm = endXMm;
        EndZMm = endZMm;
        WidthMm = widthMm;
        CosAlpha = dx / widthMm;
        SinAlpha = dz / widthMm;
        OrientationAngleRad = Math.Atan2(dz, dx);
        RegionId = regionId;
        RegionKind = regionKind;
    }

    public int StripIndex { get; }
    public int StripId { get; }
    public int StartNodeIndex { get; }
    public int EndNodeIndex { get; }
    public double StartXMm { get; }
    public double StartZMm { get; }
    public double EndXMm { get; }
    public double EndZMm { get; }
    public double WidthMm { get; }
    public double CosAlpha { get; }
    public double SinAlpha { get; }
    public double OrientationAngleRad { get; }
    public string RegionId { get; }
    public SectionRegionKind RegionKind { get; }

    public static StripLocalFrame FromMesh(SectionMesh mesh, int stripIndex)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        if ((uint)stripIndex >= (uint)mesh.Strips.Count)
        {
            throw new ArgumentOutOfRangeException(
                nameof(stripIndex),
                stripIndex,
                $"Strip index must be in [0, {mesh.Strips.Count - 1}].");
        }

        SectionStrip strip = mesh.Strips[stripIndex];
        int startIdx = mesh.ExternalNodeIdToIndex[strip.StartNodeId];
        int endIdx = mesh.ExternalNodeIdToIndex[strip.EndNodeId];
        SectionNode startNode = mesh.Nodes[startIdx];
        SectionNode endNode = mesh.Nodes[endIdx];

        return new StripLocalFrame(
            stripIndex: stripIndex,
            stripId: strip.Id,
            startNodeIndex: startIdx,
            endNodeIndex: endIdx,
            startXMm: startNode.XMm,
            startZMm: startNode.ZMm,
            endXMm: endNode.XMm,
            endZMm: endNode.ZMm,
            regionId: strip.RegionId,
            regionKind: strip.RegionKind);
    }

    /// <summary>Transforms global cross-section displacement (U, W) into strip local (u, w).</summary>
    public (double LocalU, double LocalW) GlobalToLocal(double globalU, double globalW)
        => ((CosAlpha * globalU) + (SinAlpha * globalW),
            (-SinAlpha * globalU) + (CosAlpha * globalW));

    /// <summary>Transforms strip local displacement (u, w) into global cross-section (U, W).</summary>
    public (double GlobalU, double GlobalW) LocalToGlobal(double localU, double localW)
        => ((CosAlpha * localU) - (SinAlpha * localW),
            (SinAlpha * localU) + (CosAlpha * localW));

    /// <summary>Evaluates reference midline cross-section position (x, z) in mm at normalized transverse eta in [0, 1].</summary>
    public Point2DMm EvaluateReferenceCrossSectionMm(double eta)
    {
        ValidateEta(eta);
        double oneMinusEta = 1.0 - eta;
        return new Point2DMm(
            xMm: (oneMinusEta * StartXMm) + (eta * EndXMm),
            zMm: (oneMinusEta * StartZMm) + (eta * EndZMm));
    }

    /// <summary>
    /// Evaluates cubic Hermite basis weights (N1, N2, N3, N4) for local normal displacement w(eta)
    /// and their derivatives (dN1/ds, dN2/ds, dN3/ds, dN4/ds) with respect to physical arc length s = eta * b.
    /// </summary>
    public static void EvaluateHermiteBasis(
        double eta,
        double stripWidthMm,
        out double n1,
        out double n2,
        out double n3,
        out double n4,
        out double dn1Ds,
        out double dn2Ds,
        out double dn3Ds,
        out double dn4Ds)
    {
        ValidateEta(eta);
        UnitConverter.RequirePositiveFinite(stripWidthMm, nameof(stripWidthMm));

        double eta2 = eta * eta;
        double eta3 = eta2 * eta;

        n1 = 1.0 - (3.0 * eta2) + (2.0 * eta3);
        n2 = stripWidthMm * (eta3 - (2.0 * eta2) + eta);
        n3 = (3.0 * eta2) - (2.0 * eta3);
        n4 = stripWidthMm * (eta3 - eta2);

        double invB = 1.0 / stripWidthMm;
        dn1Ds = ((-6.0 * eta) + (6.0 * eta2)) * invB;
        dn2Ds = (3.0 * eta2) - (4.0 * eta) + 1.0;
        dn3Ds = ((6.0 * eta) - (6.0 * eta2)) * invB;
        dn4Ds = (3.0 * eta2) - (2.0 * eta);
    }

    /// <summary>
    /// Interpolates strip local displacements (u, v, w) and local normal slope dw/ds at normalized
    /// transverse coordinate <paramref name="eta"/> in [0, 1] for a single longitudinal term's nodal DOFs.
    /// </summary>
    public void InterpolateTermLocal(
        double eta,
        double globalU1,
        double globalV1,
        double globalW1,
        double rotationR1,
        double globalU2,
        double globalV2,
        double globalW2,
        double rotationR2,
        out double localU,
        out double localV,
        out double localW,
        out double localSlopeDwDs)
    {
        EvaluateHermiteBasis(
            eta,
            WidthMm,
            out double n1,
            out double n2,
            out double n3,
            out double n4,
            out double dn1Ds,
            out double dn2Ds,
            out double dn3Ds,
            out double dn4Ds);

        (double u1, double w1) = GlobalToLocal(globalU1, globalW1);
        (double u2, double w2) = GlobalToLocal(globalU2, globalW2);

        double oneMinusEta = 1.0 - eta;
        localU = (oneMinusEta * u1) + (eta * u2);
        localV = (oneMinusEta * globalV1) + (eta * globalV2);
        localW = (n1 * w1) + (n2 * rotationR1) + (n3 * w2) + (n4 * rotationR2);
        localSlopeDwDs = (dn1Ds * w1) + (dn2Ds * rotationR1) + (dn3Ds * w2) + (dn4Ds * rotationR2);
    }

    private static void ValidateEta(double eta)
    {
        UnitConverter.RequireFinite(eta, nameof(eta));
        if (eta < 0.0 || eta > 1.0)
        {
            throw new ArgumentOutOfRangeException(nameof(eta), eta, "Normalized transverse coordinate eta must be in [0, 1].");
        }
    }
}
