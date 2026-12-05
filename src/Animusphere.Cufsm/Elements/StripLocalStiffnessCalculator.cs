using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Longitudinal;

namespace Animusphere.Cufsm.Elements;

/// <summary>
/// Scalar-path finite strip local elastic stiffness (<c>k_l</c>) and local geometric stiffness (<c>kg_l</c>)
/// calculator for v1 longitudinal boundary conditions (S-S, C-C, S-C) and arbitrary strictly ascending
/// positive longitudinal term sets (including sparse term sets).
/// <para>
/// Upstream reference: <c>cufsm-git @ ab449cef8d05bb489df591d2e5b4e74571a793f5</c>,
/// <c>analysis/klocal.m</c> (lines 27-100), <c>analysis/kglocal.m</c> (lines 27-74),
/// and <c>analysis/BC_I1_5.m</c> (lines 20-98, consumed via <see cref="LongitudinalIntegralCalculator"/>).
/// </para>
/// <para>
/// Local DOF ordering per longitudinal term slot (8 DOFs):
/// <c>[0:u1, 1:v1, 2:u2, 3:v2, 4:w1, 5:r1, 6:w2, 7:r2]</c>.
/// Membrane DOFs (0..3) and flexural DOFs (4..7) are block-decoupled in local strip coordinates.
/// </para>
/// <para>
/// Canonical units (N, mm, MPa):
/// translational-translational entries have units <c>N/mm</c>,
/// translational-rotational entries have units <c>N</c>,
/// rotational-rotational entries have units <c>N*mm</c>.
/// Because all formulas are dimensionally homogeneous, any consistent (Force, Length) unit system
/// (such as upstream kip/in/ksi benchmarks) is preserved identically.
/// </para>
/// </summary>
public static class StripLocalStiffnessCalculator
{
    public const int LocalDofsPerTerm = 8;
    public const string MethodVersion = "1.0.0";
    public const string UpstreamReference =
        "cufsm-git@ab449cef8d05bb489df591d2e5b4e74571a793f5 (analysis/klocal.m, analysis/kglocal.m, analysis/BC_I1_5.m)";

    /// <summary>
    /// Computes the 8x8 local elastic stiffness sub-block <c>k_mp</c> for term pair
    /// (<paramref name="rowTermM"/>, <paramref name="columnTermP"/>) in column-major layout (length 64).
    /// </summary>
    public static void ComputeLocalElasticBlock(
        in StripConstitutiveConstants constitutive,
        double stripWidth,
        double length,
        int rowTermM,
        int columnTermP,
        in LongitudinalIntegralSet integrals,
        Span<double> block8x8ColumnMajor)
    {
        if (block8x8ColumnMajor.Length != 64)
        {
            throw new ArgumentException("Block span must have exact length 64 (8x8).", nameof(block8x8ColumnMajor));
        }

        double b = UnitConverter.RequirePositiveFinite(stripWidth, nameof(stripWidth));
        double a = UnitConverter.RequirePositiveFinite(length, nameof(length));
        if (rowTermM <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(rowTermM), rowTermM, "Longitudinal term m must be >= 1.");
        }

        if (columnTermP <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(columnTermP), columnTermP, "Longitudinal term p must be >= 1.");
        }

        block8x8ColumnMajor.Clear();

        double i1 = integrals.I1Mm;
        double i2 = integrals.I2PerMm;
        double i3 = integrals.I3PerMm;
        double i4 = integrals.I4PerMm3;
        double i5 = integrals.I5PerMm;

        if (i1 == 0.0 && i2 == 0.0 && i3 == 0.0 && i4 == 0.0 && i5 == 0.0)
        {
            return;
        }

        double um = rowTermM * Math.PI;
        double up = columnTermP * Math.PI;
        double c1 = um / a;
        double c2 = up / a;

        double e1 = constitutive.E1;
        double e2 = constitutive.E2;
        double nuX = constitutive.NuX;
        double g = constitutive.G;
        double t = constitutive.Thickness;
        double e2NuX = e2 * nuX;

        // Membrane 4x4 block km_mp (rows 0..3, cols 0..3) per analysis/klocal.m lines 51-70
        double km00 = ((e1 * i1 / b) + (g * b * i5 / 3.0)) * t;
        double km01 = ((e2NuX * (-0.5 / c2) * i3) - (g * i5 / (2.0 * c2))) * t;
        double km02 = ((-e1 * i1 / b) + (g * b * i5 / 6.0)) * t;
        double km03 = ((e2NuX * (-0.5 / c2) * i3) + (g * i5 / (2.0 * c2))) * t;

        double km10 = ((e2NuX * (-0.5 / c1) * i2) - (g * i5 / (2.0 * c1))) * t;
        double km11 = ((e2 * b * i4 / (3.0 * c1 * c2)) + (g * i5 / (b * c1 * c2))) * t;
        double km12 = ((e2NuX * (0.5 / c1) * i2) - (g * i5 / (2.0 * c1))) * t;
        double km13 = ((e2 * b * i4 / (6.0 * c1 * c2)) - (g * i5 / (b * c1 * c2))) * t;

        double km20 = km02;
        double km21 = ((e2NuX * (0.5 / c2) * i3) - (g * i5 / (2.0 * c2))) * t;
        double km22 = km00;
        double km23 = ((e2NuX * (0.5 / c2) * i3) + (g * i5 / (2.0 * c2))) * t;

        double km30 = ((e2NuX * (-0.5 / c1) * i2) + (g * i5 / (2.0 * c1))) * t;
        double km31 = km13;
        double km32 = ((e2NuX * (0.5 / c1) * i2) + (g * i5 / (2.0 * c1))) * t;
        double km33 = km11;

        // Write km_mp into column-major 8x8 block (col * 8 + row)
        block8x8ColumnMajor[0] = km00;
        block8x8ColumnMajor[1] = km10;
        block8x8ColumnMajor[2] = km20;
        block8x8ColumnMajor[3] = km30;

        block8x8ColumnMajor[8] = km01;
        block8x8ColumnMajor[9] = km11;
        block8x8ColumnMajor[10] = km21;
        block8x8ColumnMajor[11] = km31;

        block8x8ColumnMajor[16] = km02;
        block8x8ColumnMajor[17] = km12;
        block8x8ColumnMajor[18] = km22;
        block8x8ColumnMajor[19] = km32;

        block8x8ColumnMajor[24] = km03;
        block8x8ColumnMajor[25] = km13;
        block8x8ColumnMajor[26] = km23;
        block8x8ColumnMajor[27] = km33;

        // Flexural 4x4 block kf_mp (rows 4..7, cols 4..7) per analysis/klocal.m lines 74-92
        double dx = constitutive.Dx;
        double dy = constitutive.Dy;
        double d1 = constitutive.D1;
        double dxy = constitutive.Dxy;

        double b2 = b * b;
        double b3 = b2 * b;
        double b4 = b2 * b2;
        double b5 = b4 * b;
        double b6 = b3 * b3;
        double invDenom = 1.0 / (420.0 * b3);

        double kf00 = ((5040.0 * dx * i1) - (504.0 * b2 * d1 * i2) - (504.0 * b2 * d1 * i3) + (156.0 * b4 * dy * i4) + (2016.0 * b2 * dxy * i5)) * invDenom;
        double kf01 = ((2520.0 * b * dx * i1) - (462.0 * b3 * d1 * i2) - (42.0 * b3 * d1 * i3) + (22.0 * b5 * dy * i4) + (168.0 * b3 * dxy * i5)) * invDenom;
        double kf02 = ((-5040.0 * dx * i1) + (504.0 * b2 * d1 * i2) + (504.0 * b2 * d1 * i3) + (54.0 * b4 * dy * i4) - (2016.0 * b2 * dxy * i5)) * invDenom;
        double kf03 = ((2520.0 * b * dx * i1) - (42.0 * b3 * d1 * i2) - (42.0 * b3 * d1 * i3) - (13.0 * b5 * dy * i4) + (168.0 * b3 * dxy * i5)) * invDenom;

        double kf10 = ((2520.0 * b * dx * i1) - (462.0 * b3 * d1 * i3) - (42.0 * b3 * d1 * i2) + (22.0 * b5 * dy * i4) + (168.0 * b3 * dxy * i5)) * invDenom;
        double kf11 = ((1680.0 * b2 * dx * i1) - (56.0 * b4 * d1 * i2) - (56.0 * b4 * d1 * i3) + (4.0 * b6 * dy * i4) + (224.0 * b4 * dxy * i5)) * invDenom;
        double kf12 = ((-2520.0 * b * dx * i1) + (42.0 * b3 * d1 * i2) + (42.0 * b3 * d1 * i3) + (13.0 * b5 * dy * i4) - (168.0 * b3 * dxy * i5)) * invDenom;
        double kf13 = ((840.0 * b2 * dx * i1) + (14.0 * b4 * d1 * i2) + (14.0 * b4 * d1 * i3) - (3.0 * b6 * dy * i4) - (56.0 * b4 * dxy * i5)) * invDenom;

        double kf20 = kf02;
        double kf21 = kf12;
        double kf22 = kf00;
        double kf23 = ((-2520.0 * b * dx * i1) + (462.0 * b3 * d1 * i2) + (42.0 * b3 * d1 * i3) - (22.0 * b5 * dy * i4) - (168.0 * b3 * dxy * i5)) * invDenom;

        double kf30 = kf03;
        double kf31 = kf13;
        double kf32 = ((-2520.0 * b * dx * i1) + (462.0 * b3 * d1 * i3) + (42.0 * b3 * d1 * i2) - (22.0 * b5 * dy * i4) - (168.0 * b3 * dxy * i5)) * invDenom;
        double kf33 = kf11;

        // Write kf_mp into column-major 8x8 block (cols 4..7, rows 4..7)
        block8x8ColumnMajor[36] = kf00;
        block8x8ColumnMajor[37] = kf10;
        block8x8ColumnMajor[38] = kf20;
        block8x8ColumnMajor[39] = kf30;

        block8x8ColumnMajor[44] = kf01;
        block8x8ColumnMajor[45] = kf11;
        block8x8ColumnMajor[46] = kf21;
        block8x8ColumnMajor[47] = kf31;

        block8x8ColumnMajor[52] = kf02;
        block8x8ColumnMajor[53] = kf12;
        block8x8ColumnMajor[54] = kf22;
        block8x8ColumnMajor[55] = kf32;

        block8x8ColumnMajor[60] = kf03;
        block8x8ColumnMajor[61] = kf13;
        block8x8ColumnMajor[62] = kf23;
        block8x8ColumnMajor[63] = kf33;
    }

    /// <summary>
    /// Computes the 8x8 local geometric stiffness sub-block <c>kg_mp</c> for term pair
    /// (<paramref name="rowTermM"/>, <paramref name="columnTermP"/>) in column-major layout (length 64).
    /// Linear longitudinal traction varies from <paramref name="startTractionTy1"/> at node 1 (<c>eta=0</c>)
    /// to <paramref name="endTractionTy2"/> at node 2 (<c>eta=1</c>), with compression positive (<c>Ty = sigma * t</c>).
    /// </summary>
    public static void ComputeLocalGeometricBlock(
        double stripWidth,
        double length,
        double startTractionTy1,
        double endTractionTy2,
        int rowTermM,
        int columnTermP,
        in LongitudinalIntegralSet integrals,
        Span<double> block8x8ColumnMajor)
    {
        if (block8x8ColumnMajor.Length != 64)
        {
            throw new ArgumentException("Block span must have exact length 64 (8x8).", nameof(block8x8ColumnMajor));
        }

        double b = UnitConverter.RequirePositiveFinite(stripWidth, nameof(stripWidth));
        double a = UnitConverter.RequirePositiveFinite(length, nameof(length));
        double ty1 = UnitConverter.RequireFinite(startTractionTy1, nameof(startTractionTy1));
        double ty2 = UnitConverter.RequireFinite(endTractionTy2, nameof(endTractionTy2));
        if (rowTermM <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(rowTermM), rowTermM, "Longitudinal term m must be >= 1.");
        }

        if (columnTermP <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(columnTermP), columnTermP, "Longitudinal term p must be >= 1.");
        }

        block8x8ColumnMajor.Clear();

        double i4 = integrals.I4PerMm3;
        double i5 = integrals.I5PerMm;
        if ((i4 == 0.0 && i5 == 0.0) || (ty1 == 0.0 && ty2 == 0.0))
        {
            return;
        }

        double um = rowTermM * Math.PI;
        double up = columnTermP * Math.PI;

        // Membrane stability 4x4 block gm_mp (rows 0..3, cols 0..3) per analysis/kglocal.m lines 42-49
        double t31 = (3.0 * ty1) + ty2;
        double t11 = ty1 + ty2;
        double t13 = ty1 + (3.0 * ty2);

        double memUFactor = (b * i5) / 12.0;
        double gm00 = t31 * memUFactor;
        double gm02 = t11 * memUFactor;
        double gm22 = t13 * memUFactor;

        double memVFactor = (b * a * a * i4) / (12.0 * um * up);
        double gm11 = t31 * memVFactor;
        double gm13 = t11 * memVFactor;
        double gm33 = t13 * memVFactor;

        block8x8ColumnMajor[0] = gm00;
        block8x8ColumnMajor[2] = gm02;
        block8x8ColumnMajor[9] = gm11;
        block8x8ColumnMajor[11] = gm13;
        block8x8ColumnMajor[16] = gm02;
        block8x8ColumnMajor[18] = gm22;
        block8x8ColumnMajor[25] = gm13;
        block8x8ColumnMajor[27] = gm33;

        // Flexural stability 4x4 block gf_mp (rows 4..7, cols 4..7) per analysis/kglocal.m lines 52-67
        double b2 = b * b;
        double b3 = b2 * b;

        double gf00 = ((10.0 * ty1) + (3.0 * ty2)) * b * i5 / 35.0;
        double gf01 = ((15.0 * ty1) + (7.0 * ty2)) * b2 * i5 / 420.0;
        double gf02 = 9.0 * t11 * b * i5 / 140.0;
        double gf03 = -((7.0 * ty1) + (6.0 * ty2)) * b2 * i5 / 420.0;

        double gf11 = ((5.0 * ty1) + (3.0 * ty2)) * b3 * i5 / 840.0;
        double gf12 = ((6.0 * ty1) + (7.0 * ty2)) * b2 * i5 / 420.0;
        double gf13 = -t11 * b3 * i5 / 280.0;

        double gf22 = ((3.0 * ty1) + (10.0 * ty2)) * b * i5 / 35.0;
        double gf23 = -((7.0 * ty1) + (15.0 * ty2)) * b2 * i5 / 420.0;

        double gf33 = ((3.0 * ty1) + (5.0 * ty2)) * b3 * i5 / 840.0;

        block8x8ColumnMajor[36] = gf00;
        block8x8ColumnMajor[37] = gf01;
        block8x8ColumnMajor[38] = gf02;
        block8x8ColumnMajor[39] = gf03;

        block8x8ColumnMajor[44] = gf01;
        block8x8ColumnMajor[45] = gf11;
        block8x8ColumnMajor[46] = gf12;
        block8x8ColumnMajor[47] = gf13;

        block8x8ColumnMajor[52] = gf02;
        block8x8ColumnMajor[53] = gf12;
        block8x8ColumnMajor[54] = gf22;
        block8x8ColumnMajor[55] = gf23;

        block8x8ColumnMajor[60] = gf03;
        block8x8ColumnMajor[61] = gf13;
        block8x8ColumnMajor[62] = gf23;
        block8x8ColumnMajor[63] = gf33;
    }

    /// <summary>
    /// Computes the complete <c>(8*p) x (8*p)</c> local elastic stiffness matrix <c>k_l</c> for a finite strip.
    /// </summary>
    public static DenseMatrixBuffer ComputeLocalElasticStiffness(
        MaterialDefinition material,
        double thickness,
        double stripWidth,
        LongitudinalExpansionSpec expansion,
        LongitudinalIntegralTable? precomputedIntegrals = null,
        MatrixStorageOrder storageOrder = MatrixStorageOrder.ColumnMajor)
    {
        ArgumentNullException.ThrowIfNull(material);
        ArgumentNullException.ThrowIfNull(expansion);

        StripConstitutiveConstants constitutive = StripConstitutiveConstants.FromMaterial(material, thickness);
        return ComputeLocalElasticStiffness(constitutive, stripWidth, expansion, precomputedIntegrals, storageOrder);
    }

    /// <summary>
    /// Computes the complete <c>(8*p) x (8*p)</c> local elastic stiffness matrix <c>k_l</c> using precomputed constitutive constants.
    /// </summary>
    public static DenseMatrixBuffer ComputeLocalElasticStiffness(
        in StripConstitutiveConstants constitutive,
        double stripWidth,
        LongitudinalExpansionSpec expansion,
        LongitudinalIntegralTable? precomputedIntegrals = null,
        MatrixStorageOrder storageOrder = MatrixStorageOrder.ColumnMajor)
    {
        ArgumentNullException.ThrowIfNull(expansion);
        double b = UnitConverter.RequirePositiveFinite(stripWidth, nameof(stripWidth));
        LongitudinalIntegralTable table = ResolveIntegralTable(expansion, precomputedIntegrals);

        int termCount = expansion.Terms.Count;
        int dim = LocalDofsPerTerm * termCount;
        int totalEntries = DenseMatrixBuffer.ValidateAndComputeElementCount(dim, dim);
        var buffer = new double[totalEntries];
        Span<double> block = stackalloc double[64];

        for (int rowSlot = 0; rowSlot < termCount; rowSlot++)
        {
            int m = expansion.Terms[rowSlot];
            for (int colSlot = 0; colSlot < termCount; colSlot++)
            {
                LongitudinalIntegralSet integrals = table.GetBySlot(rowSlot, colSlot);
                if (!integrals.IsCoupled)
                {
                    continue;
                }

                int p = expansion.Terms[colSlot];
                ComputeLocalElasticBlock(in constitutive, b, expansion.LengthMm, m, p, in integrals, block);
                WriteBlock8x8(buffer, dim, rowSlot, colSlot, block, storageOrder);
            }
        }

        return DenseMatrixBuffer.WrapOwned(dim, dim, buffer, storageOrder);
    }

    /// <summary>
    /// Computes the complete <c>(8*p) x (8*p)</c> local geometric stiffness matrix <c>kg_l</c> for a finite strip.
    /// </summary>
    public static DenseMatrixBuffer ComputeLocalGeometricStiffness(
        double stripWidth,
        double startTractionTy1,
        double endTractionTy2,
        LongitudinalExpansionSpec expansion,
        LongitudinalIntegralTable? precomputedIntegrals = null,
        MatrixStorageOrder storageOrder = MatrixStorageOrder.ColumnMajor)
    {
        ArgumentNullException.ThrowIfNull(expansion);
        double b = UnitConverter.RequirePositiveFinite(stripWidth, nameof(stripWidth));
        double ty1 = UnitConverter.RequireFinite(startTractionTy1, nameof(startTractionTy1));
        double ty2 = UnitConverter.RequireFinite(endTractionTy2, nameof(endTractionTy2));
        LongitudinalIntegralTable table = ResolveIntegralTable(expansion, precomputedIntegrals);

        int termCount = expansion.Terms.Count;
        int dim = LocalDofsPerTerm * termCount;
        int totalEntries = DenseMatrixBuffer.ValidateAndComputeElementCount(dim, dim);
        var buffer = new double[totalEntries];

        if (ty1 == 0.0 && ty2 == 0.0)
        {
            return DenseMatrixBuffer.WrapOwned(dim, dim, buffer, storageOrder);
        }

        Span<double> block = stackalloc double[64];

        for (int rowSlot = 0; rowSlot < termCount; rowSlot++)
        {
            int m = expansion.Terms[rowSlot];
            for (int colSlot = 0; colSlot < termCount; colSlot++)
            {
                LongitudinalIntegralSet integrals = table.GetBySlot(rowSlot, colSlot);
                if (!integrals.IsCoupled)
                {
                    continue;
                }

                int p = expansion.Terms[colSlot];
                ComputeLocalGeometricBlock(b, expansion.LengthMm, ty1, ty2, m, p, in integrals, block);
                WriteBlock8x8(buffer, dim, rowSlot, colSlot, block, storageOrder);
            }
        }

        return DenseMatrixBuffer.WrapOwned(dim, dim, buffer, storageOrder);
    }

    internal static LongitudinalIntegralTable ResolveIntegralTable(
        LongitudinalExpansionSpec expansion,
        LongitudinalIntegralTable? precomputedIntegrals)
    {
        if (precomputedIntegrals is null)
        {
            return LongitudinalIntegralCalculator.ComputeTable(expansion);
        }

        LongitudinalExpansionSpec tableSpec = precomputedIntegrals.Specification;
        if (tableSpec.EndCondition != expansion.EndCondition ||
            tableSpec.LengthKind != expansion.LengthKind ||
            tableSpec.LengthMm != expansion.LengthMm ||
            tableSpec.Terms.Count != expansion.Terms.Count)
        {
            throw new ArgumentException(
                "Precomputed LongitudinalIntegralTable does not match the target LongitudinalExpansionSpec.",
                nameof(precomputedIntegrals));
        }

        for (int i = 0; i < expansion.Terms.Count; i++)
        {
            if (tableSpec.Terms[i] != expansion.Terms[i])
            {
                throw new ArgumentException(
                    "Precomputed LongitudinalIntegralTable terms do not match the target LongitudinalExpansionSpec.",
                    nameof(precomputedIntegrals));
            }
        }

        return precomputedIntegrals;
    }

    internal static void WriteBlock8x8(
        double[] destination,
        int dim,
        int rowSlot,
        int colSlot,
        ReadOnlySpan<double> block8x8ColumnMajor,
        MatrixStorageOrder storageOrder)
    {
        int rowBase = rowSlot * LocalDofsPerTerm;
        int colBase = colSlot * LocalDofsPerTerm;

        if (storageOrder == MatrixStorageOrder.ColumnMajor)
        {
            for (int c = 0; c < LocalDofsPerTerm; c++)
            {
                int dstColOffset = (colBase + c) * dim + rowBase;
                int srcColOffset = c * LocalDofsPerTerm;
                for (int r = 0; r < LocalDofsPerTerm; r++)
                {
                    destination[dstColOffset + r] = block8x8ColumnMajor[srcColOffset + r];
                }
            }
        }
        else
        {
            for (int r = 0; r < LocalDofsPerTerm; r++)
            {
                int dstRowOffset = (rowBase + r) * dim + colBase;
                for (int c = 0; c < LocalDofsPerTerm; c++)
                {
                    destination[dstRowOffset + c] = block8x8ColumnMajor[(c * LocalDofsPerTerm) + r];
                }
            }
        }
    }
}
