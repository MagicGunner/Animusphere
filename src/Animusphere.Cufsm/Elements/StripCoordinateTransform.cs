using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Longitudinal;

namespace Animusphere.Cufsm.Elements;

/// <summary>
/// Local-to-global orthogonal coordinate transformation for finite strip element matrices,
/// matching upstream <c>analysis/trans.m</c> and <c>analysis/elemprop.m</c>
/// (<c>cufsm-git @ ab449cef8d05bb489df591d2e5b4e74571a793f5</c>).
/// <para>
/// For a directed strip from <c>(x1, z1)</c> to <c>(x2, z2)</c> with <c>c = cos(alpha) = (x2 - x1) / b</c>
/// and <c>s = sin(alpha) = (z2 - z1) / b</c>:
/// <code>
/// d_global = Gamma * d_local
/// U_i = c * u_i - s * w_i,   V_i = v_i,   W_i = s * u_i + c * w_i,   R_i = r_i
/// k_global  = Gamma * k_local  * Gamma^T
/// kg_global = Gamma * kg_local * Gamma^T
/// </code>
/// </para>
/// </summary>
public static class StripCoordinateTransform
{
    public const string MethodVersion = "1.0.0";
    public const string UpstreamReference =
        "cufsm-git@ab449cef8d05bb489df591d2e5b4e74571a793f5 (analysis/trans.m, analysis/elemprop.m)";

    /// <summary>
    /// Builds the 8x8 orthogonal rotation matrix <c>gam</c> for a single longitudinal term
    /// in DOF order <c>[u1, v1, u2, v2, w1, r1, w2, r2]</c>.
    /// </summary>
    public static DenseMatrixBuffer BuildSingleTermRotationMatrix(
        double cosAlpha,
        double sinAlpha,
        MatrixStorageOrder storageOrder = MatrixStorageOrder.ColumnMajor)
    {
        ValidateDirectionCosines(cosAlpha, sinAlpha);
        return BuildMultiTermRotationMatrix(cosAlpha, sinAlpha, termCount: 1, storageOrder);
    }

    /// <summary>
    /// Builds the 8x8 orthogonal rotation matrix <c>gam</c> from orientation angle <paramref name="alphaRad"/> (radians).
    /// </summary>
    public static DenseMatrixBuffer BuildSingleTermRotationMatrixFromAngle(
        double alphaRad,
        MatrixStorageOrder storageOrder = MatrixStorageOrder.ColumnMajor)
    {
        UnitConverter.RequireFinite(alphaRad, nameof(alphaRad));
        (double s, double c) = Math.SinCos(alphaRad);
        return BuildMultiTermRotationMatrix(c, s, termCount: 1, storageOrder);
    }

    /// <summary>
    /// Builds the block-diagonal <c>(8*p) x (8*p)</c> orthogonal transformation matrix <c>Gamma</c>
    /// for <paramref name="termCount"/> longitudinal terms.
    /// </summary>
    public static DenseMatrixBuffer BuildMultiTermRotationMatrix(
        double cosAlpha,
        double sinAlpha,
        int termCount,
        MatrixStorageOrder storageOrder = MatrixStorageOrder.ColumnMajor)
    {
        ValidateDirectionCosines(cosAlpha, sinAlpha);
        if (termCount < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(termCount), termCount, "Term count must be >= 1.");
        }

        int dim = StripLocalStiffnessCalculator.LocalDofsPerTerm * termCount;
        int totalEntries = DenseMatrixBuffer.ValidateAndComputeElementCount(dim, dim);
        var buffer = new double[totalEntries];

        for (int t = 0; t < termCount; t++)
        {
            int o = t * StripLocalStiffnessCalculator.LocalDofsPerTerm;

            // Row 0: [ c, 0, 0, 0,-s, 0, 0, 0]
            Set(buffer, dim, storageOrder, o + 0, o + 0, cosAlpha);
            Set(buffer, dim, storageOrder, o + 0, o + 4, -sinAlpha);

            // Row 1: [ 0, 1, 0, 0, 0, 0, 0, 0]
            Set(buffer, dim, storageOrder, o + 1, o + 1, 1.0);

            // Row 2: [ 0, 0, c, 0, 0, 0,-s, 0]
            Set(buffer, dim, storageOrder, o + 2, o + 2, cosAlpha);
            Set(buffer, dim, storageOrder, o + 2, o + 6, -sinAlpha);

            // Row 3: [ 0, 0, 0, 1, 0, 0, 0, 0]
            Set(buffer, dim, storageOrder, o + 3, o + 3, 1.0);

            // Row 4: [ s, 0, 0, 0, c, 0, 0, 0]
            Set(buffer, dim, storageOrder, o + 4, o + 0, sinAlpha);
            Set(buffer, dim, storageOrder, o + 4, o + 4, cosAlpha);

            // Row 5: [ 0, 0, 0, 0, 0, 1, 0, 0]
            Set(buffer, dim, storageOrder, o + 5, o + 5, 1.0);

            // Row 6: [ 0, 0, s, 0, 0, 0, c, 0]
            Set(buffer, dim, storageOrder, o + 6, o + 2, sinAlpha);
            Set(buffer, dim, storageOrder, o + 6, o + 6, cosAlpha);

            // Row 7: [ 0, 0, 0, 0, 0, 0, 0, 1]
            Set(buffer, dim, storageOrder, o + 7, o + 7, 1.0);
        }

        return DenseMatrixBuffer.WrapOwned(dim, dim, buffer, storageOrder);
    }

    /// <summary>
    /// Transforms a single 8x8 local sub-block <c>A_local</c> (column-major, length 64) to global coordinates
    /// via <c>A_global = gam * A_local * gam^T</c>, writing the result in column-major layout (length 64).
    /// </summary>
    public static void TransformLocalBlockToGlobal(
        ReadOnlySpan<double> local8x8ColumnMajor,
        double cosAlpha,
        double sinAlpha,
        Span<double> global8x8ColumnMajor)
    {
        if (local8x8ColumnMajor.Length != 64)
        {
            throw new ArgumentException("Local block span must have exact length 64 (8x8).", nameof(local8x8ColumnMajor));
        }

        if (global8x8ColumnMajor.Length != 64)
        {
            throw new ArgumentException("Global block span must have exact length 64 (8x8).", nameof(global8x8ColumnMajor));
        }

        ValidateDirectionCosines(cosAlpha, sinAlpha);

        // Step 1: temp = gam * A_local
        // Rows affected by gam:
        //   row 0 <- c * r0 - s * r4
        //   row 4 <- s * r0 + c * r4
        //   row 2 <- c * r2 - s * r6
        //   row 6 <- s * r2 + c * r6
        //   rows 1, 3, 5, 7 unchanged
        Span<double> temp = stackalloc double[64];
        for (int col = 0; col < 8; col++)
        {
            int o = col * 8;
            double r0 = local8x8ColumnMajor[o + 0];
            double r1 = local8x8ColumnMajor[o + 1];
            double r2 = local8x8ColumnMajor[o + 2];
            double r3 = local8x8ColumnMajor[o + 3];
            double r4 = local8x8ColumnMajor[o + 4];
            double r5 = local8x8ColumnMajor[o + 5];
            double r6 = local8x8ColumnMajor[o + 6];
            double r7 = local8x8ColumnMajor[o + 7];

            temp[o + 0] = (cosAlpha * r0) - (sinAlpha * r4);
            temp[o + 1] = r1;
            temp[o + 2] = (cosAlpha * r2) - (sinAlpha * r6);
            temp[o + 3] = r3;
            temp[o + 4] = (sinAlpha * r0) + (cosAlpha * r4);
            temp[o + 5] = r5;
            temp[o + 6] = (sinAlpha * r2) + (cosAlpha * r6);
            temp[o + 7] = r7;
        }

        // Step 2: global = temp * gam^T
        // Columns affected by gam^T:
        //   col 0 <- c * c0 - s * c4
        //   col 4 <- s * c0 + c * c4
        //   col 2 <- c * c2 - s * c6
        //   col 6 <- s * c2 + c * c6
        //   cols 1, 3, 5, 7 unchanged
        for (int row = 0; row < 8; row++)
        {
            double c0 = temp[0 + row];
            double c1 = temp[8 + row];
            double c2 = temp[16 + row];
            double c3 = temp[24 + row];
            double c4 = temp[32 + row];
            double c5 = temp[40 + row];
            double c6 = temp[48 + row];
            double c7 = temp[56 + row];

            global8x8ColumnMajor[0 + row] = (cosAlpha * c0) - (sinAlpha * c4);
            global8x8ColumnMajor[8 + row] = c1;
            global8x8ColumnMajor[16 + row] = (cosAlpha * c2) - (sinAlpha * c6);
            global8x8ColumnMajor[24 + row] = c3;
            global8x8ColumnMajor[32 + row] = (sinAlpha * c0) + (cosAlpha * c4);
            global8x8ColumnMajor[40 + row] = c5;
            global8x8ColumnMajor[48 + row] = (sinAlpha * c2) + (cosAlpha * c6);
            global8x8ColumnMajor[56 + row] = c7;
        }
    }

    /// <summary>
    /// Transforms a complete <c>(8*p) x (8*p)</c> local strip matrix into global coordinates via
    /// <c>Gamma * localMatrix * Gamma^T</c>, leveraging the exact block-diagonal structure of <c>Gamma</c>.
    /// </summary>
    public static DenseMatrixBuffer TransformLocalToGlobal(
        DenseMatrixBuffer localMatrix,
        double cosAlpha,
        double sinAlpha,
        MatrixStorageOrder? targetStorageOrder = null)
    {
        ArgumentNullException.ThrowIfNull(localMatrix);
        ValidateDirectionCosines(cosAlpha, sinAlpha);

        if (!localMatrix.IsSquare ||
            localMatrix.RowCount == 0 ||
            localMatrix.RowCount % StripLocalStiffnessCalculator.LocalDofsPerTerm != 0)
        {
            throw new ArgumentException(
                $"Local strip matrix must be square with dimension 8*p (actual {localMatrix.RowCount} x {localMatrix.ColumnCount}).",
                nameof(localMatrix));
        }

        int dim = localMatrix.RowCount;
        int termCount = dim / StripLocalStiffnessCalculator.LocalDofsPerTerm;
        MatrixStorageOrder outOrder = targetStorageOrder ?? localMatrix.StorageOrder;
        if (!Enum.IsDefined(outOrder))
        {
            throw new ArgumentOutOfRangeException(nameof(targetStorageOrder), outOrder, "Unknown matrix storage order.");
        }

        var result = new double[localMatrix.Length];
        Span<double> localBlock = stackalloc double[64];
        Span<double> globalBlock = stackalloc double[64];

        for (int rowSlot = 0; rowSlot < termCount; rowSlot++)
        {
            int rowBase = rowSlot * StripLocalStiffnessCalculator.LocalDofsPerTerm;
            for (int colSlot = 0; colSlot < termCount; colSlot++)
            {
                int colBase = colSlot * StripLocalStiffnessCalculator.LocalDofsPerTerm;
                bool anyNonZero = false;
                for (int c = 0; c < 8; c++)
                {
                    int blockColOffset = c * 8;
                    for (int r = 0; r < 8; r++)
                    {
                        double val = localMatrix[rowBase + r, colBase + c];
                        localBlock[blockColOffset + r] = val;
                        if (val != 0.0)
                        {
                            anyNonZero = true;
                        }
                    }
                }

                if (!anyNonZero)
                {
                    continue;
                }

                TransformLocalBlockToGlobal(localBlock, cosAlpha, sinAlpha, globalBlock);
                StripLocalStiffnessCalculator.WriteBlock8x8(result, dim, rowSlot, colSlot, globalBlock, outOrder);
            }
        }

        return DenseMatrixBuffer.WrapOwned(dim, dim, result, outOrder);
    }

    /// <summary>
    /// Computes both local (<c>k_l</c>, <c>kg_l</c>) and global (<c>k</c>, <c>kg</c>) element matrices
    /// together with symmetry diagnostics for a single strip of <paramref name="mesh"/>.
    /// </summary>
    public static StripElementMatrices ComputeStripElementMatrices(
        SectionMesh mesh,
        int stripIndex,
        MaterialDefinition material,
        double startStressMpa,
        double endStressMpa,
        LongitudinalExpansionSpec expansion,
        LongitudinalIntegralTable? precomputedIntegrals = null,
        MatrixStorageOrder storageOrder = MatrixStorageOrder.ColumnMajor)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(material);
        ArgumentNullException.ThrowIfNull(expansion);
        UnitConverter.RequireFinite(startStressMpa, nameof(startStressMpa));
        UnitConverter.RequireFinite(endStressMpa, nameof(endStressMpa));

        StripElementGeometry geom = StripElementGeometry.FromMesh(mesh, stripIndex);
        if (!string.Equals(geom.MaterialId, material.Id, StringComparison.Ordinal))
        {
            throw new ArgumentException(
                $"Strip '{geom.StripId}' references material '{geom.MaterialId}', which does not match provided material '{material.Id}'.",
                nameof(material));
        }

        LongitudinalIntegralTable table = StripLocalStiffnessCalculator.ResolveIntegralTable(expansion, precomputedIntegrals);
        StripConstitutiveConstants constitutive = StripConstitutiveConstants.FromMaterial(material, geom.ThicknessMm);

        double ty1 = startStressMpa * geom.ThicknessMm;
        double ty2 = endStressMpa * geom.ThicknessMm;

        DenseMatrixBuffer kLocal = StripLocalStiffnessCalculator.ComputeLocalElasticStiffness(
            in constitutive,
            geom.WidthMm,
            expansion,
            table,
            storageOrder);

        DenseMatrixBuffer kgLocal = StripLocalStiffnessCalculator.ComputeLocalGeometricStiffness(
            geom.WidthMm,
            ty1,
            ty2,
            expansion,
            table,
            storageOrder);

        DenseMatrixBuffer kGlobal = TransformLocalToGlobal(kLocal, geom.CosAlpha, geom.SinAlpha, storageOrder);
        DenseMatrixBuffer kgGlobal = TransformLocalToGlobal(kgLocal, geom.CosAlpha, geom.SinAlpha, storageOrder);

        return new StripElementMatrices(
            Geometry: geom,
            Expansion: expansion,
            StartTractionNPerMm: ty1,
            EndTractionNPerMm: ty2,
            LocalElasticStiffness: kLocal,
            LocalGeometricStiffness: kgLocal,
            GlobalElasticStiffness: kGlobal,
            GlobalGeometricStiffness: kgGlobal,
            LocalElasticSymmetry: kLocal.ComputeSymmetryMetrics(),
            LocalGeometricSymmetry: kgLocal.ComputeSymmetryMetrics(),
            GlobalElasticSymmetry: kGlobal.ComputeSymmetryMetrics(),
            GlobalGeometricSymmetry: kgGlobal.ComputeSymmetryMetrics(),
            MethodVersion: MethodVersion,
            UpstreamReference: $"{StripLocalStiffnessCalculator.UpstreamReference}; {UpstreamReference}");
    }

    private static void ValidateDirectionCosines(double cosAlpha, double sinAlpha)
    {
        UnitConverter.RequireFinite(cosAlpha, nameof(cosAlpha));
        UnitConverter.RequireFinite(sinAlpha, nameof(sinAlpha));

        double normSq = (cosAlpha * cosAlpha) + (sinAlpha * sinAlpha);
        if (Math.Abs(normSq - 1.0) > 1e-10)
        {
            throw new ArgumentException(
                $"Direction cosines (cos={cosAlpha}, sin={sinAlpha}) must satisfy cos^2 + sin^2 = 1 (actual {normSq}).");
        }
    }

    private static void Set(double[] buffer, int dim, MatrixStorageOrder storageOrder, int row, int col, double value)
    {
        buffer[DenseMatrixBuffer.ComputeFlatIndex(row, col, dim, dim, storageOrder)] = value;
    }
}
