using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Elements;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Longitudinal;
using Animusphere.Cufsm.Reconstruction;
using Xunit;

namespace Animusphere.Cufsm.Tests.J;

public sealed class ElementMatricesAndTransformTests
{
    // 10-point Gauss-Legendre nodes and weights on [-1, 1] (exact for polynomials up to degree 19)
    private static readonly double[] GlNodes =
    [
        -0.97390652851717172008, -0.86506336668898451073, -0.67940956829902440623,
        -0.43339539412924719080, -0.14887433898163121088,  0.14887433898163121088,
         0.43339539412924719080,  0.67940956829902440623,  0.86506336668898451073,
         0.97390652851717172008
    ];

    private static readonly double[] GlWeights =
    [
        0.06667134430868813759, 0.14945134915058059315, 0.21908636251598204399,
        0.26926671930999635509, 0.29552422471475287017, 0.29552422471475287017,
        0.26926671930999635509, 0.21908636251598204399, 0.14945134915058059315,
        0.06667134430868813759
    ];

    [Theory]
    [InlineData(EndConditionKind.SimplySupported, 1, 1)]
    [InlineData(EndConditionKind.SimplySupported, 1, 2)]
    [InlineData(EndConditionKind.SimplySupported, 3, 3)]
    [InlineData(EndConditionKind.ClampedClamped, 1, 1)]
    [InlineData(EndConditionKind.ClampedClamped, 2, 2)]
    [InlineData(EndConditionKind.ClampedClamped, 1, 3)]
    [InlineData(EndConditionKind.ClampedClamped, 3, 1)]
    [InlineData(EndConditionKind.ClampedClamped, 1, 2)]
    [InlineData(EndConditionKind.SimplySupportedClamped, 1, 1)]
    [InlineData(EndConditionKind.SimplySupportedClamped, 1, 2)]
    [InlineData(EndConditionKind.SimplySupportedClamped, 2, 1)]
    [InlineData(EndConditionKind.SimplySupportedClamped, 1, 3)]
    public void LocalElasticAndGeometricBlocks_MatchIndependent2DGaussLegendreQuadrature(
        EndConditionKind bc,
        int m,
        int p)
    {
        // Use a symmetric orthotropic material (nuX * Ey == nuY * Ex) with linearly varying tension-compression traction.
        const double ex = 210_000.0;
        const double ey = 140_000.0;
        const double nuX = 0.30;
        const double nuY = nuX * ex / ey; // 0.45 => nuX * Ey = 42000 == nuY * Ex
        const double g = 65_000.0;
        const double t = 3.5;
        const double b = 42.0;
        const double a = 600.0;
        const double ty1 = 12.5 * t;
        const double ty2 = -7.3 * t;

        MaterialDefinition mat = MaterialDefinition.CreateUpstreamPreserved(
            "ortho",
            "Orthotropic Test Material",
            MaterialModel.OrthotropicLinearElastic,
            ex,
            ey,
            nuX,
            nuY,
            g,
            "first-principles-quadrature-test",
            UnitSystemId.CanonicalMillimeterNewtonMpa);

        StripConstitutiveConstants c = StripConstitutiveConstants.FromMaterial(mat, t);
        LongitudinalIntegralSet integrals = LongitudinalIntegralCalculator.ComputePair(bc, m, p, a);

        double[] kAnalytic = new double[64];
        double[] kgAnalytic = new double[64];
        StripLocalStiffnessCalculator.ComputeLocalElasticBlock(in c, b, a, m, p, in integrals, kAnalytic);
        StripLocalStiffnessCalculator.ComputeLocalGeometricBlock(b, a, ty1, ty2, m, p, in integrals, kgAnalytic);

        // Independent numerical integration of virtual work over (s in [0, b], y in [0, a])
        (double[,] kNum, double[,] kgNum) = IntegrateStripBlocksNumerically(bc, m, p, a, b, c, ty1, ty2);

        double maxKRef = 0.0;
        double maxKgRef = 0.0;
        double maxKDiff = 0.0;
        double maxKgDiff = 0.0;

        for (int col = 0; col < 8; col++)
        {
            for (int row = 0; row < 8; row++)
            {
                double ka = kAnalytic[col * 8 + row];
                double kga = kgAnalytic[col * 8 + row];
                double kn = kNum[row, col];
                double kgn = kgNum[row, col];

                maxKRef = Math.Max(maxKRef, Math.Abs(kn));
                maxKgRef = Math.Max(maxKgRef, Math.Abs(kgn));
                maxKDiff = Math.Max(maxKDiff, Math.Abs(ka - kn));
                maxKgDiff = Math.Max(maxKgDiff, Math.Abs(kga - kgn));
            }
        }

        if (!LongitudinalIntegralCalculator.IsCoupledPair(bc, m, p))
        {
            Assert.All(kAnalytic, v => Assert.Equal(0.0, v));
            Assert.All(kgAnalytic, v => Assert.Equal(0.0, v));
        }

        double kScale = Math.Max(maxKRef, (c.E1 * c.Thickness * a) / b);
        double kgScale = Math.Max(maxKgRef, Math.Max(Math.Abs(ty1), Math.Abs(ty2)) * b / a);
        double kTol = 1e-11 * kScale;
        double kgTol = 1e-11 * kgScale;

        Assert.True(maxKDiff <= kTol, $"BC={bc} ({m},{p}) k_local quadrature diff {maxKDiff:E3} > {kTol:E3}");
        Assert.True(maxKgDiff <= kgTol, $"BC={bc} ({m},{p}) kg_local quadrature diff {maxKgDiff:E3} > {kgTol:E3}");
    }

    [Fact]
    public void LocalStiffness_SatisfiesExactThicknessAndUnitScalingLaws()
    {
        MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel();
        LongitudinalExpansionSpec exp = LongitudinalExpansionSpec.ForPhysicalMember(1200.0, EndConditionKind.ClampedClamped, [1, 3]);

        // 1. Thickness scaling: Km ~ t, Kf ~ t^3, Kg (fixed stress) ~ t
        const double b = 50.0;
        const double t1 = 2.0;
        const double t2 = 4.0; // ratio = 2
        const double s1 = 100.0;
        const double s2 = -40.0;

        DenseMatrixBuffer k1 = StripLocalStiffnessCalculator.ComputeLocalElasticStiffness(steel, t1, b, exp);
        DenseMatrixBuffer k2 = StripLocalStiffnessCalculator.ComputeLocalElasticStiffness(steel, t2, b, exp);
        DenseMatrixBuffer kg1 = StripLocalStiffnessCalculator.ComputeLocalGeometricStiffness(b, s1 * t1, s2 * t1, exp);
        DenseMatrixBuffer kg2 = StripLocalStiffnessCalculator.ComputeLocalGeometricStiffness(b, s1 * t2, s2 * t2, exp);

        for (int row = 0; row < k1.RowCount; row++)
        {
            int localRow = row % 8;
            for (int col = 0; col < k1.ColumnCount; col++)
            {
                int localCol = col % 8;
                double expectedKRatio = (localRow < 4 && localCol < 4) ? 2.0 : 8.0;
                if (Math.Abs(k1[row, col]) > 1e-12)
                {
                    Assert.Equal(k1[row, col] * expectedKRatio, k2[row, col], precision: 9);
                }

                if (Math.Abs(kg1[row, col]) > 1e-12)
                {
                    Assert.Equal(kg1[row, col] * 2.0, kg2[row, col], precision: 9);
                }
            }
        }

        // 2. Dimensional scaling (kip, in, ksi -> N, mm, MPa)
        const double inchToMm = 25.4;
        const double kipToN = 4448.2216152605;
        const double ksiToMpa = kipToN / (inchToMm * inchToMm);

        MaterialDefinition matIn = MaterialDefinition.CreateUpstreamPreserved(
            "us", "US Steel", MaterialModel.IsotropicLinearElastic,
            29500.0, 29500.0, 0.3, 0.3, 11346.15, "test");
        MaterialDefinition matMm = MaterialDefinition.CreateUpstreamPreserved(
            "si", "SI Steel", MaterialModel.IsotropicLinearElastic,
            29500.0 * ksiToMpa, 29500.0 * ksiToMpa, 0.3, 0.3, 11346.15 * ksiToMpa, "test",
            UnitSystemId.CanonicalMillimeterNewtonMpa);

        LongitudinalExpansionSpec expIn = LongitudinalExpansionSpec.ForPhysicalMember(60.0, EndConditionKind.SimplySupportedClamped, [1, 2]);
        LongitudinalExpansionSpec expMm = LongitudinalExpansionSpec.ForPhysicalMember(60.0 * inchToMm, EndConditionKind.SimplySupportedClamped, [1, 2]);

        DenseMatrixBuffer kIn = StripLocalStiffnessCalculator.ComputeLocalElasticStiffness(matIn, 0.1, 2.5, expIn);
        DenseMatrixBuffer kMm = StripLocalStiffnessCalculator.ComputeLocalElasticStiffness(matMm, 0.1 * inchToMm, 2.5 * inchToMm, expMm);
        DenseMatrixBuffer kgIn = StripLocalStiffnessCalculator.ComputeLocalGeometricStiffness(2.5, 50.0 * 0.1, -20.0 * 0.1, expIn);
        DenseMatrixBuffer kgMm = StripLocalStiffnessCalculator.ComputeLocalGeometricStiffness(
            2.5 * inchToMm,
            50.0 * ksiToMpa * 0.1 * inchToMm,
            -20.0 * ksiToMpa * 0.1 * inchToMm,
            expMm);

        for (int r = 0; r < kIn.RowCount; r++)
        {
            bool rIsRot = (r % 8) is 5 or 7;
            for (int c = 0; c < kIn.ColumnCount; c++)
            {
                bool cIsRot = (c % 8) is 5 or 7;
                double scale = (rIsRot, cIsRot) switch
                {
                    (false, false) => kipToN / inchToMm, // Force / Length
                    (true, true) => kipToN * inchToMm,   // Force * Length
                    _ => kipToN                          // Force
                };

                AssertRelClose(kIn[r, c] * scale, kMm[r, c], 1e-12);
                AssertRelClose(kgIn[r, c] * scale, kgMm[r, c], 1e-12);
            }
        }
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(30.0)]
    [InlineData(45.0)]
    [InlineData(90.0)]
    [InlineData(135.0)]
    [InlineData(180.0)]
    [InlineData(-90.0)]
    [InlineData(-150.0)]
    public void CoordinateTransform_IsOrthogonalMatchesDenseProductAndPreservesSymmetry(double angleDeg)
    {
        double alpha = angleDeg * Math.PI / 180.0;
        (double sinA, double cosA) = Math.SinCos(alpha);

        // 1. Verify Gamma^T * Gamma = I and Gamma * Gamma^T = I for multi-term expansion
        const int termCount = 3;
        DenseMatrixBuffer gamma = StripCoordinateTransform.BuildMultiTermRotationMatrix(cosA, sinA, termCount);
        int dim = 8 * termCount;
        Assert.Equal(dim, gamma.RowCount);
        Assert.Equal(dim, gamma.ColumnCount);

        for (int i = 0; i < dim; i++)
        {
            for (int j = 0; j < dim; j++)
            {
                double gtG = 0.0;
                double gGt = 0.0;
                for (int k = 0; k < dim; k++)
                {
                    gtG += gamma[k, i] * gamma[k, j];
                    gGt += gamma[i, k] * gamma[j, k];
                }

                double expected = i == j ? 1.0 : 0.0;
                Assert.True(Math.Abs(gtG - expected) < 1e-14);
                Assert.True(Math.Abs(gGt - expected) < 1e-14);
            }
        }

        // 2. Verify blockwise TransformLocalToGlobal matches explicit dense Gamma * K_l * Gamma^T
        MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel();
        LongitudinalExpansionSpec exp = LongitudinalExpansionSpec.ForPhysicalMember(1500.0, EndConditionKind.SimplySupportedClamped, [1, 2, 3]);
        DenseMatrixBuffer kLocal = StripLocalStiffnessCalculator.ComputeLocalElasticStiffness(steel, 3.0, 45.0, exp);
        DenseMatrixBuffer kgLocal = StripLocalStiffnessCalculator.ComputeLocalGeometricStiffness(45.0, 240.0, -120.0, exp);

        DenseMatrixBuffer kGlobal = StripCoordinateTransform.TransformLocalToGlobal(kLocal, cosA, sinA);
        DenseMatrixBuffer kgGlobal = StripCoordinateTransform.TransformLocalToGlobal(kgLocal, cosA, sinA);

        double[,] kDenseRef = MultiplyTriple(gamma, kLocal);
        double[,] kgDenseRef = MultiplyTriple(gamma, kgLocal);

        AssertMatrixClose(kDenseRef, kGlobal, 1e-13);
        AssertMatrixClose(kgDenseRef, kgGlobal, 1e-13);

        // 3. Verify symmetry of local and global matrices
        Assert.True(kLocal.ComputeSymmetryMetrics().RelativeFrobeniusAsymmetry < 1e-14);
        Assert.True(kgLocal.ComputeSymmetryMetrics().RelativeFrobeniusAsymmetry < 1e-14);
        Assert.True(kGlobal.ComputeSymmetryMetrics().RelativeFrobeniusAsymmetry < 1e-14);
        Assert.True(kgGlobal.ComputeSymmetryMetrics().RelativeFrobeniusAsymmetry < 1e-14);

        // 4. Verify RowMajor <-> ColumnMajor storage order consistency
        DenseMatrixBuffer kGlobalRowMajor = StripCoordinateTransform.TransformLocalToGlobal(kLocal, cosA, sinA, MatrixStorageOrder.RowMajor);
        DenseMatrixBuffer kGlobalRoundTrip = kGlobalRowMajor.ToStorageOrder(MatrixStorageOrder.ColumnMajor);
        Assert.Equal(kGlobal.Values.ToArray(), kGlobalRoundTrip.Values.ToArray());
    }

    [Fact]
    public void SingleInclinedStripReversal_ProducesIdenticalGlobalElementMatricesAfterNodeSwap()
    {
        MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel();
        LongitudinalExpansionSpec exp = LongitudinalExpansionSpec.ForPhysicalMember(1800.0, EndConditionKind.ClampedClamped, [1, 3, 5]);

        var meshFwd = new SectionMesh(
            "inclined-fwd",
            SectionGeometrySourceKind.CustomManualMesh,
            SectionTopologyKind.Open,
            [new SectionNode(10, 12.0, -5.0), new SectionNode(25, 48.0, 31.0)],
            [new SectionStrip(1, 10, 25, 3.2, steel.Id, "web")]);

        var meshRev = new SectionMesh(
            "inclined-rev",
            SectionGeometrySourceKind.CustomManualMesh,
            SectionTopologyKind.Open,
            [new SectionNode(10, 12.0, -5.0), new SectionNode(25, 48.0, 31.0)],
            [new SectionStrip(1, 25, 10, 3.2, steel.Id, "web")]);

        const double sigma10 = 150.0;
        const double sigma25 = -85.0;

        StripElementMatrices fwd = StripCoordinateTransform.ComputeStripElementMatrices(meshFwd, 0, steel, sigma10, sigma25, exp);
        StripElementMatrices rev = StripCoordinateTransform.ComputeStripElementMatrices(meshRev, 0, steel, sigma25, sigma10, exp);

        // Swapping start/end nodes permutes each 8-DOF term block: [U1,V1,U2,V2,W1,R1,W2,R2] <-> [U2,V2,U1,V1,W2,R2,W1,R1]
        int[] swapWithinTerm = [2, 3, 0, 1, 6, 7, 4, 5];
        int dim = fwd.GlobalElasticStiffness.RowCount;

        double maxKDiff = 0.0;
        double maxKgDiff = 0.0;
        double maxKRef = fwd.GlobalElasticSymmetry.MaxAbsEntry;
        double maxKgRef = fwd.GlobalGeometricSymmetry.MaxAbsEntry;

        for (int r = 0; r < dim; r++)
        {
            int rSwapped = (r / 8) * 8 + swapWithinTerm[r % 8];
            for (int c = 0; c < dim; c++)
            {
                int cSwapped = (c / 8) * 8 + swapWithinTerm[c % 8];
                maxKDiff = Math.Max(maxKDiff, Math.Abs(fwd.GlobalElasticStiffness[r, c] - rev.GlobalElasticStiffness[rSwapped, cSwapped]));
                maxKgDiff = Math.Max(maxKgDiff, Math.Abs(fwd.GlobalGeometricStiffness[r, c] - rev.GlobalGeometricStiffness[rSwapped, cSwapped]));
            }
        }

        Assert.True(maxKDiff <= 1e-13 * maxKRef, $"Reversed strip K diff {maxKDiff:E3} exceeded tolerance.");
        Assert.True(maxKgDiff <= 1e-13 * maxKgRef, $"Reversed strip Kg diff {maxKgDiff:E3} exceeded tolerance.");
    }

    private static (double[,] K, double[,] Kg) IntegrateStripBlocksNumerically(
        EndConditionKind bc,
        int m,
        int p,
        double a,
        double b,
        StripConstitutiveConstants c,
        double ty1,
        double ty2)
    {
        // Composite Gauss-Legendre in y (16 panels x 10 points = 160 points, exact for trig products up to m+p <= 10)
        // and 10-point Gauss-Legendre in eta in [0, 1] (exact for polynomials up to degree 19).
        const int yPanels = 16;
        double dyPanel = a / yPanels;

        // First compute longitudinal scalar integrals numerically (independent of BC_I1_5 closed forms!)
        double i1 = 0.0, i2 = 0.0, i3 = 0.0, i4 = 0.0, i5 = 0.0;
        for (int panel = 0; panel < yPanels; panel++)
        {
            double yStart = panel * dyPanel;
            double halfDy = 0.5 * dyPanel;
            double midY = yStart + halfDy;
            for (int q = 0; q < GlNodes.Length; q++)
            {
                double y = midY + (halfDy * GlNodes[q]);
                double xi = y / a;
                double wY = halfDy * GlWeights[q];

                LongitudinalBasisValue sm = LongitudinalBasisFunctions.EvaluateAtNormalizedPosition(bc, m, xi, a);
                LongitudinalBasisValue sp = LongitudinalBasisFunctions.EvaluateAtNormalizedPosition(bc, p, xi, a);

                i1 += wY * sm.Value * sp.Value;
                i2 += wY * sm.SecondDerivativePerMm2 * sp.Value;
                i3 += wY * sm.Value * sp.SecondDerivativePerMm2;
                i4 += wY * sm.SecondDerivativePerMm2 * sp.SecondDerivativePerMm2;
                i5 += wY * sm.FirstDerivativePerMm * sp.FirstDerivativePerMm;
            }
        }

        // Now integrate transverse shape functions and their derivatives numerically over s = eta * b in [0, b].
        var kNum = new double[8, 8];
        var kgNum = new double[8, 8];
        double um = m * Math.PI;
        double up = p * Math.PI;
        double invC1 = a / um;
        double invC2 = a / up;

        for (int q = 0; q < GlNodes.Length; q++)
        {
            double eta = 0.5 * (GlNodes[q] + 1.0);
            double wS = 0.5 * b * GlWeights[q];

            // Linear membrane shape functions N_u, N_v and d/ds
            double n1 = 1.0 - eta;
            double n2 = eta;
            double dn1 = -1.0 / b;
            double dn2 = 1.0 / b;

            // Cubic Hermite flexural shape functions H_1..H_4, dH/ds, d^2H/ds^2
            StripLocalFrame.EvaluateHermiteBasis(
                eta,
                b,
                out double h1, out double h2, out double h3, out double h4,
                out double dh1, out double dh2, out double dh3, out double dh4);

            double invB2 = 1.0 / (b * b);
            double d2h1 = (-6.0 + (12.0 * eta)) * invB2;
            double d2h2 = ((6.0 * eta) - 4.0) / b;
            double d2h3 = (6.0 - (12.0 * eta)) * invB2;
            double d2h4 = ((6.0 * eta) - 2.0) / b;

            // Membrane strain-displacement basis:
            // u(s,y) = (n1*u1 + n2*u2) * Y_m(y)
            // v(s,y) = (n1*v1 + n2*v2) * (a/(m*pi)) * Y_m'(y)
            // eps_x = du/ds = (dn1*u1 + dn2*u2) * Y_m
            // eps_y = dv/dy = (n1*v1 + n2*v2) * (a/(m*pi)) * Y_m''
            // gamma_xy = du/dy + dv/ds = (n1*u1 + n2*u2)*Y_m' + (dn1*v1 + dn2*v2)*(a/(m*pi))*Y_m'
            double[] bx = [dn1, 0.0, dn2, 0.0];
            double[] byRow = [0.0, n1 * invC1, 0.0, n2 * invC1];
            double[] byCol = [0.0, n1 * invC2, 0.0, n2 * invC2];
            double[] bxyRow = [n1, dn1 * invC1, n2, dn2 * invC1];
            double[] bxyCol = [n1, dn1 * invC2, n2, dn2 * invC2];

            double ty = ((1.0 - eta) * ty1) + (eta * ty2);
            double[] nuShape = [n1, 0.0, n2, 0.0];
            double[] nvShape = [0.0, n1, 0.0, n2];

            for (int r = 0; r < 4; r++)
            {
                for (int col = 0; col < 4; col++)
                {
                    // Membrane elastic stiffness integral
                    double km =
                        (c.E1 * bx[r] * bx[col] * i1)
                        + (c.E2 * c.NuX * bx[r] * byCol[col] * i3)
                        + (c.E2 * c.NuX * byRow[r] * bx[col] * i2)
                        + (c.E2 * byRow[r] * byCol[col] * i4)
                        + (c.G * bxyRow[r] * bxyCol[col] * i5);
                    kNum[r, col] += wS * c.Thickness * km;

                    // Membrane geometric stiffness: integral Ty * (du/dy * du/dy + dv/dy * dv/dy) dA
                    double gm =
                        (ty * nuShape[r] * nuShape[col] * i5)
                        + (ty * nvShape[r] * nvShape[col] * invC1 * invC2 * i4);
                    kgNum[r, col] += wS * gm;
                }
            }

            // Flexural strain-displacement basis (Kirchhoff plate):
            // kappa_x = -d^2w/ds^2 = -d2h * Y_m
            // kappa_y = -d^2w/dy^2 = -h * Y_m''
            // kappa_xy = 2 * d^2w/(ds dy) = 2 * dh * Y_m'
            double[] h = [h1, h2, h3, h4];
            double[] dh = [dh1, dh2, dh3, dh4];
            double[] d2h = [d2h1, d2h2, d2h3, d2h4];

            for (int r = 0; r < 4; r++)
            {
                for (int col = 0; col < 4; col++)
                {
                    double kf =
                        (c.Dx * d2h[r] * d2h[col] * i1)
                        + (c.D1 * d2h[r] * h[col] * i3)
                        + (c.D1 * h[r] * d2h[col] * i2)
                        + (c.Dy * h[r] * h[col] * i4)
                        + (4.0 * c.Dxy * dh[r] * dh[col] * i5);
                    kNum[4 + r, 4 + col] += wS * kf;

                    // Flexural geometric stiffness: integral Ty * (dw/dy * dw/dy) dA
                    kgNum[4 + r, 4 + col] += wS * ty * h[r] * h[col] * i5;
                }
            }
        }

        return (kNum, kgNum);
    }

    private static double[,] MultiplyTriple(DenseMatrixBuffer gamma, DenseMatrixBuffer local)
    {
        int n = gamma.RowCount;
        var tmp = new double[n, n];
        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j < n; j++)
            {
                double sum = 0.0;
                for (int k = 0; k < n; k++)
                {
                    sum += gamma[i, k] * local[k, j];
                }

                tmp[i, j] = sum;
            }
        }

        var res = new double[n, n];
        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j < n; j++)
            {
                double sum = 0.0;
                for (int k = 0; k < n; k++)
                {
                    sum += tmp[i, k] * gamma[j, k];
                }

                res[i, j] = sum;
            }
        }

        return res;
    }

    private static void AssertMatrixClose(double[,] expected, DenseMatrixBuffer actual, double relTol)
    {
        double diffSq = 0.0;
        double refSq = 0.0;
        for (int r = 0; r < actual.RowCount; r++)
        {
            for (int c = 0; c < actual.ColumnCount; c++)
            {
                double e = expected[r, c];
                double d = actual[r, c] - e;
                diffSq += d * d;
                refSq += e * e;
            }
        }

        double relErr = refSq > 0.0 ? Math.Sqrt(diffSq / refSq) : Math.Sqrt(diffSq);
        Assert.True(relErr <= relTol, $"Relative Frobenius error {relErr:E3} exceeded {relTol:E3}.");
    }

    private static void AssertRelClose(double expected, double actual, double relTol)
    {
        double denom = Math.Max(1.0, Math.Abs(expected));
        Assert.True(
            Math.Abs(actual - expected) <= relTol * denom,
            $"Expected {expected:G17}, actual {actual:G17}, relDiff={Math.Abs(actual - expected) / denom:E3}.");
    }
}
