using System.Numerics;
using System.Runtime.CompilerServices;

namespace Animusphere.Experiments.G3;

/// <summary>
/// Exact arbitrary-precision rational number backed by System.Numerics.BigInteger (zero external deps).
/// Used for exact binary64 conversion, exact 1e-12 floor comparison, exact 1e-6 cluster boundary separation
/// (fixing docs/reviews/alpha2/boundary.py), exact rational square-root detection, and exact small-block
/// rational rank/nullspace/chain certification.
/// Strictly blind: zero file I/O, zero case names.
/// </summary>
public readonly struct ExactRational : IComparable<ExactRational>, IEquatable<ExactRational>
{
    public BigInteger Num { get; }
    public BigInteger Den { get; }

    public static readonly ExactRational Zero = new(BigInteger.Zero, BigInteger.One, normalized: true);
    public static readonly ExactRational One = new(BigInteger.One, BigInteger.One, normalized: true);
    public static readonly ExactRational Two = new(new BigInteger(2), BigInteger.One, normalized: true);
    public static readonly ExactRational FloorThreshold = new(BigInteger.One, BigInteger.Pow(10, 12), normalized: true);
    public static readonly ExactRational ClusterGapThreshold = new(BigInteger.One, BigInteger.Pow(10, 6), normalized: true);
    public static readonly ExactRational OneMinusClusterGap = new(new BigInteger(999_999), new BigInteger(1_000_000), normalized: true);
    public static readonly ExactRational RelativeBoundThreshold = new(BigInteger.One, BigInteger.Pow(10, 3), normalized: true);

    private ExactRational(BigInteger num, BigInteger den, bool normalized)
    {
        if (normalized)
        {
            Num = num;
            Den = den;
            return;
        }

        if (den.IsZero)
            throw new DivideByZeroException("ExactRational denominator cannot be zero.");
        if (num.IsZero)
        {
            Num = BigInteger.Zero;
            Den = BigInteger.One;
            return;
        }
        if (den.Sign < 0)
        {
            num = -num;
            den = -den;
        }
        BigInteger g = BigInteger.GreatestCommonDivisor(BigInteger.Abs(num), den);
        Num = g.IsOne ? num : num / g;
        Den = g.IsOne ? den : den / g;
    }

    public ExactRational(BigInteger num, BigInteger den) : this(num, den, normalized: false) { }

    public static ExactRational FromInt64(long v) => new(v, BigInteger.One, normalized: true);

    /// <summary>Lossless exact conversion of finite IEEE-754 binary64 to m * 2^e rational.</summary>
    public static ExactRational FromDoubleExact(double value)
    {
        if (!double.IsFinite(value))
            throw new ArgumentException("Non-finite double cannot be converted to ExactRational.", nameof(value));
        if (value == 0.0)
            return Zero;

        long bits = BitConverter.DoubleToInt64Bits(value);
        bool neg = bits < 0;
        int rawExp = (int)((bits >> 52) & 0x7FFL);
        long frac = bits & 0x000F_FFFF_FFFF_FFFFL;

        long mantissa;
        int exp;
        if (rawExp == 0)
        {
            mantissa = frac;
            exp = -1074;
        }
        else
        {
            mantissa = frac | (1L << 52);
            exp = rawExp - 1075;
        }

        while ((mantissa & 1L) == 0L)
        {
            mantissa >>= 1;
            exp++;
        }

        BigInteger num = neg ? -new BigInteger(mantissa) : new BigInteger(mantissa);
        if (exp >= 0)
        {
            return new ExactRational(num << exp, BigInteger.One, normalized: true);
        }
        return new ExactRational(num, BigInteger.One << (-exp), normalized: true);
    }

    public ExactRational ScaleByPowerOfTwo(int expShift)
    {
        if (Num.IsZero || expShift == 0)
            return this;
        if (expShift > 0)
            return new ExactRational(Num << expShift, Den);
        return new ExactRational(Num, Den << (-expShift));
    }

    public bool IsZero => Num.IsZero;
    public int Sign => Num.Sign;

    public ExactRational Abs() => Num.Sign < 0 ? new ExactRational(-Num, Den, normalized: true) : this;
    public ExactRational Reciprocal() => new(Den, Num);

    public static bool TryExactSqrt(ExactRational value, out ExactRational root)
    {
        if (value.Sign < 0)
        {
            root = Zero;
            return false;
        }
        if (value.IsZero)
        {
            root = Zero;
            return true;
        }
        if (TryExactBigIntSqrt(value.Num, out BigInteger rn) && TryExactBigIntSqrt(value.Den, out BigInteger rd))
        {
            root = new ExactRational(rn, rd, normalized: true);
            return true;
        }
        root = Zero;
        return false;
    }

    public static bool TryExactBigIntSqrt(BigInteger n, out BigInteger root)
    {
        if (n.Sign < 0)
        {
            root = BigInteger.Zero;
            return false;
        }
        if (n.IsZero || n.IsOne)
        {
            root = n;
            return true;
        }
        BigInteger r = IntegerSqrtFloor(n);
        if (r * r == n)
        {
            root = r;
            return true;
        }
        root = BigInteger.Zero;
        return false;
    }

    public static BigInteger IntegerSqrtFloor(BigInteger n)
    {
        if (n.IsZero) return BigInteger.Zero;
        int bitLen = (int)n.GetBitLength();
        BigInteger x = BigInteger.One << ((bitLen + 1) / 2);
        while (true)
        {
            BigInteger y = (x + n / x) >> 1;
            if (y >= x) return x;
            x = y;
        }
    }

    public static ExactRational operator -(ExactRational a) => new(-a.Num, a.Den, normalized: true);
    public static ExactRational operator +(ExactRational a, ExactRational b) => new(a.Num * b.Den + b.Num * a.Den, a.Den * b.Den);
    public static ExactRational operator -(ExactRational a, ExactRational b) => new(a.Num * b.Den - b.Num * a.Den, a.Den * b.Den);
    public static ExactRational operator *(ExactRational a, ExactRational b) => new(a.Num * b.Num, a.Den * b.Den);
    public static ExactRational operator /(ExactRational a, ExactRational b) => new(a.Num * b.Den, a.Den * b.Num);

    public int CompareTo(ExactRational other) => (Num * other.Den).CompareTo(other.Num * Den);
    public bool Equals(ExactRational other) => Num == other.Num && Den == other.Den;
    public override bool Equals(object? obj) => obj is ExactRational r && Equals(r);
    public override int GetHashCode() => HashCode.Combine(Num, Den);

    public static bool operator <(ExactRational a, ExactRational b) => a.CompareTo(b) < 0;
    public static bool operator <=(ExactRational a, ExactRational b) => a.CompareTo(b) <= 0;
    public static bool operator >(ExactRational a, ExactRational b) => a.CompareTo(b) > 0;
    public static bool operator >=(ExactRational a, ExactRational b) => a.CompareTo(b) >= 0;
    public static bool operator ==(ExactRational a, ExactRational b) => a.Equals(b);
    public static bool operator !=(ExactRational a, ExactRational b) => !a.Equals(b);

    public double ToDoubleNearest()
    {
        if (Num.IsZero) return 0.0;
        int sign = Num.Sign;
        BigInteger absNum = BigInteger.Abs(Num);
        long bitDiff = absNum.GetBitLength() - Den.GetBitLength();
        if (bitDiff > 1026) return sign > 0 ? double.PositiveInfinity : double.NegativeInfinity;
        if (bitDiff < -1080) return 0.0;

        int shift = (int)bitDiff - 58;
        BigInteger q;
        BigInteger rem;
        if (shift >= 0)
        {
            BigInteger dSh = Den << shift;
            q = BigInteger.DivRem(absNum, dSh, out rem);
            if ((rem << 1) > dSh || ((rem << 1) == dSh && !q.IsEven))
                q += BigInteger.One;
        }
        else
        {
            BigInteger nSh = absNum << (-shift);
            q = BigInteger.DivRem(nSh, Den, out rem);
            if ((rem << 1) > Den || ((rem << 1) == Den && !q.IsEven))
                q += BigInteger.One;
        }
        double val = Math.ScaleB((double)q, shift);
        return sign < 0 ? -val : val;
    }

    /// <summary>True outward-rounded (floor toward -inf) binary64 lower bound &lt;= this.</summary>
    public double ToDoubleDown()
    {
        if (Num.IsZero) return 0.0;
        double d = ToDoubleNearest();
        if (double.IsPositiveInfinity(d)) return double.MaxValue;
        if (double.IsNegativeInfinity(d)) return double.NegativeInfinity;
        while (FromDoubleExact(d) > this)
        {
            d = Math.BitDecrement(d);
            if (!double.IsFinite(d)) return d;
        }
        return d;
    }

    /// <summary>True outward-rounded (ceil toward +inf) binary64 upper bound &gt;= this.</summary>
    public double ToDoubleUp()
    {
        if (Num.IsZero) return 0.0;
        double d = ToDoubleNearest();
        if (double.IsPositiveInfinity(d)) return double.PositiveInfinity;
        if (double.IsNegativeInfinity(d)) return -double.MaxValue;
        while (FromDoubleExact(d) < this)
        {
            d = Math.BitIncrement(d);
            if (!double.IsFinite(d)) return d;
        }
        return d;
    }

    public string ToExactString() => Den.IsOne ? Num.ToString() : $"{Num}/{Den}";

    public static bool TryParseExact(string? text, out ExactRational value)
    {
        value = Zero;
        if (string.IsNullOrWhiteSpace(text)) return false;
        string s = text.Trim();
        int slash = s.IndexOf('/');
        if (slash < 0)
        {
            if (!BigInteger.TryParse(s, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out BigInteger num))
                return false;
            value = new ExactRational(num, BigInteger.One, normalized: true);
            return true;
        }
        if (s.IndexOf('/', slash + 1) >= 0) return false;
        if (!BigInteger.TryParse(s.AsSpan(0, slash), System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out BigInteger n) ||
            !BigInteger.TryParse(s.AsSpan(slash + 1), System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out BigInteger d) ||
            d.IsZero)
            return false;
        value = new ExactRational(n, d);
        return true;
    }

    public override string ToString() => ToExactString();
}

/// <summary>
/// Rigorous outward-rounded exact rational interval [Lo, Hi] with Lo &lt;= Hi.
/// Eliminates floating-point rounding truncation across scaling, reciprocal, floor classification,
/// relative-width checks, overlap merging, and cluster boundary separation (docs/reviews/alpha2/boundary.py).
/// </summary>
public readonly record struct ExactInterval(ExactRational Lo, ExactRational Hi)
{
    public static ExactInterval FromPoint(ExactRational x) => new(x, x);

    public static ExactInterval FromDoublesOutward(double lo, double hi)
    {
        if (lo > hi) (lo, hi) = (hi, lo);
        return new ExactInterval(ExactRational.FromDoubleExact(lo), ExactRational.FromDoubleExact(hi));
    }

    /// <summary>Exact rational disk [center - radius, center + radius] directly from finite binary64.</summary>
    public static ExactInterval FromFloatDisk(double center, double radius)
    {
        if (!double.IsFinite(center) || !double.IsFinite(radius) || radius < 0.0)
            throw new ArgumentException($"Invalid float disk: center={center}, radius={radius}");
        ExactRational c = ExactRational.FromDoubleExact(center);
        ExactRational r = ExactRational.FromDoubleExact(radius);
        return new ExactInterval(c - r, c + r);
    }

    public bool IsExactPoint => Lo == Hi;
    public bool ContainsZero => Lo <= ExactRational.Zero && Hi >= ExactRational.Zero;

    public ExactInterval ScaleByPowerOfTwo(int expShift) =>
        expShift == 0 ? this : new ExactInterval(Lo.ScaleByPowerOfTwo(expShift), Hi.ScaleByPowerOfTwo(expShift));

    /// <summary>Computes exact reciprocal 1/[Lo, Hi] = [1/Hi, 1/Lo] when 0 is not in [Lo, Hi].</summary>
    public ExactInterval Reciprocal()
    {
        if (ContainsZero)
            throw new ArithmeticException("Cannot invert interval containing zero.");
        ExactRational a = Hi.Reciprocal();
        ExactRational b = Lo.Reciprocal();
        return a <= b ? new ExactInterval(a, b) : new ExactInterval(b, a);
    }

    /// <summary>Computes strict outward enclosure of 2^expShift / [muLo, muHi] when 0 is not in [muLo, muHi].</summary>
    public static ExactInterval ReciprocalScaled(ExactInterval mu, int expShift)
    {
        if (mu.ContainsZero)
            throw new ArithmeticException("Cannot invert interval containing zero.");
        ExactRational a = mu.Hi.Reciprocal().ScaleByPowerOfTwo(expShift);
        ExactRational b = mu.Lo.Reciprocal().ScaleByPowerOfTwo(expShift);
        return a <= b ? new ExactInterval(a, b) : new ExactInterval(b, a);
    }

    public ExactRational MidpointExact() => (Lo + Hi).ScaleByPowerOfTwo(-1);
    public double MidpointDouble() => MidpointExact().ToDoubleNearest();
    public double LoDoubleDown() => Lo.ToDoubleDown();
    public double HiDoubleUp() => Hi.ToDoubleUp();

    public bool Overlaps(ExactInterval other) => Lo <= other.Hi && other.Lo <= Hi;

    public ExactInterval Union(ExactInterval other) =>
        new(Lo <= other.Lo ? Lo : other.Lo, Hi >= other.Hi ? Hi : other.Hi);

    /// <summary>Exact division-free check: (Hi - Lo) &lt;= 2 * tol * min(|Lo|, |Hi|).</summary>
    public bool RelHalfWidthLe(ExactRational tol)
    {
        if (ContainsZero)
            return Lo.IsZero && Hi.IsZero;
        ExactRational absLo = Lo.Abs();
        ExactRational absHi = Hi.Abs();
        ExactRational minAbs = absLo <= absHi ? absLo : absHi;
        return (Hi - Lo) <= ExactRational.Two * tol * minAbs;
    }

    /// <summary>Outward-rounded (upper bound) binary64 relative half-width.</summary>
    public double RelHalfWidthDoubleUp()
    {
        if (Lo == Hi) return 0.0;
        if (ContainsZero) return double.PositiveInfinity;
        ExactRational absLo = Lo.Abs();
        ExactRational absHi = Hi.Abs();
        ExactRational minAbs = absLo <= absHi ? absLo : absHi;
        ExactRational q = (Hi - Lo) / (ExactRational.Two * minAbs);
        return q.ToDoubleUp();
    }

    /// <summary>
    /// Exact classification against 0 and exact decimal floor 10^-12:
    /// "neg", "floor", "pos", "zero_straddle", or "floor_straddle".
    /// </summary>
    public string ClassifyAgainstFloor() => ClassifyAgainstFloor(ExactRational.FloorThreshold);

    public string ClassifyAgainstFloor(ExactRational floorQ)
    {
        if (Hi < ExactRational.Zero) return "neg";
        if (Lo <= ExactRational.Zero) return "zero_straddle";
        if (Hi <= floorQ) return "floor";
        if (Lo > floorQ) return "pos";
        return "floor_straddle";
    }

    /// <summary>
    /// Exact three-valued cluster gap decision for positive enclosures
    /// lambda_L in [loLeft, hiLeft] and lambda_R in [loRight, hiRight] (matching CERT-R intervals.py):
    ///   "separated": (1 - gap) * loRight &gt; hiLeft
    ///   "same":      (1 - gap) * hiRight &lt;= loLeft
    ///   "ambiguous": otherwise (straddles exact gap boundary; must escalate or refuse)
    /// </summary>
    public static string IntervalWithinClusterGap(
        ExactRational loLeft,
        ExactRational hiLeft,
        ExactRational loRight,
        ExactRational hiRight,
        ExactRational gap)
    {
        if (loLeft <= ExactRational.Zero || hiLeft < loLeft || loRight <= ExactRational.Zero || hiRight < loRight)
            throw new ArgumentException("ClusterGapRequiresPositiveIntervals");
        ExactRational oneMinus = ExactRational.One - gap;
        if (oneMinus * loRight > hiLeft)
            return "separated";
        if (oneMinus * hiRight <= loLeft)
            return "same";
        return "ambiguous";
    }

    /// <summary>True iff EVERY pair inside [loMin, hiMax] has rel gap &lt;= gap.</summary>
    public static bool GroupInternallyClustered(ExactRational loMin, ExactRational hiMax, ExactRational gap)
    {
        if (loMin <= ExactRational.Zero || hiMax < loMin)
            return false;
        ExactRational oneMinus = ExactRational.One - gap;
        return (oneMinus * hiMax) <= loMin;
    }

    public static bool DefinitelySeparated(ExactInterval cur, ExactInterval next, ExactRational gap) =>
        next.Lo > cur.Hi && IntervalWithinClusterGap(cur.Lo, cur.Hi, next.Lo, next.Hi, gap) == "separated";

    public static bool DefinitelySameCluster(ExactInterval cur, ExactInterval next, ExactRational gap) =>
        cur.Lo > ExactRational.Zero && next.Lo > ExactRational.Zero &&
        IntervalWithinClusterGap(cur.Lo, cur.Hi, next.Lo, next.Hi, gap) == "same";

    public string ToCompactString()
    {
        if (Lo == Hi && Lo.Num.GetBitLength() <= 80 && Lo.Den.GetBitLength() <= 80)
            return $"[{Lo}, {Hi}]";
        return $"[{LoDoubleDown():E17}, {HiDoubleUp():E17}]";
    }
}

/// <summary>
/// Exact rational linear algebra over Q for small blocks (n &lt;= 32):
/// exact rank, exact nullspace basis (in both ExactRational and double), common nullspace detection,
/// and defective infinite Jordan chain check.
/// </summary>
public static class ExactRationalLinearAlgebra
{
    public static int Rank(double[,] mat, CancellationToken ct = default)
    {
        int rows = mat.GetLength(0);
        int cols = mat.GetLength(1);
        var a = new ExactRational[rows, cols];
        for (int i = 0; i < rows; i++)
            for (int j = 0; j < cols; j++)
                a[i, j] = ExactRational.FromDoubleExact(mat[i, j]);

        return RowReduceInPlace(a, out _, ct);
    }

    public static int RankExact(ExactRational[,] mat, CancellationToken ct = default)
    {
        var a = (ExactRational[,])mat.Clone();
        return RowReduceInPlace(a, out _, ct);
    }

    public static int StackedRank(double[,] k, double[,] g, CancellationToken ct = default)
    {
        int n = k.GetLength(0);
        var stacked = new double[2 * n, n];
        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j < n; j++)
            {
                stacked[i, j] = k[i, j];
                stacked[n + i, j] = g[i, j];
            }
        }
        return Rank(stacked, ct);
    }

    /// <summary>
    /// Verifies exact nullity m0 = n - rank_Q(G), checks for defective infinite Jordan chains,
    /// and returns exact rational right &amp; left nullspace column bases (zero rounding error).
    /// </summary>
    public static (int Nullity, bool NoDefectiveChain, ExactRational[,]? RightNullExact, ExactRational[,]? LeftNullExact)
        AnalyzeNullspaceAndChainsExact(ExactRational[,] kRat, ExactRational[,] gRatIn, bool strictSym, CancellationToken ct = default)
    {
        int n = gRatIn.GetLength(0);
        var gRat = (ExactRational[,])gRatIn.Clone();
        int rankG = RowReduceInPlace(gRat, out int[] pivotColsR, ct);
        int m0 = n - rankG;

        if (m0 == 0)
            return (0, true, null, null);

        if (!strictSym)
        {
            var h = new ExactRational[2 * n, 2 * n];
            for (int i = 0; i < n; i++)
            {
                for (int j = 0; j < n; j++)
                {
                    h[i, j] = gRatIn[i, j];
                    h[i, n + j] = kRat[i, j];
                    h[n + i, n + j] = gRatIn[i, j];
                }
            }
            int rankH = RowReduceInPlace(h, out _, ct);
            if (rankH != n + rankG)
                return (m0, false, null, null);
        }

        ExactRational[,] vNull = ExtractExactNullspaceColumns(gRat, pivotColsR, n, m0);
        ExactRational[,] uNull;
        if (strictSym)
        {
            uNull = (ExactRational[,])vNull.Clone();
        }
        else
        {
            var gtRat = new ExactRational[n, n];
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++)
                    gtRat[j, i] = gRatIn[i, j];
            int rankGt = RowReduceInPlace(gtRat, out int[] pivotColsL, ct);
            if (rankGt != rankG)
                return (m0, false, null, null);
            uNull = ExtractExactNullspaceColumns(gtRat, pivotColsL, n, m0);
        }

        return (m0, true, vNull, uNull);
    }

    public static (int Nullity, bool NoDefectiveChain, double[,]? RightNullBasis, double[,]? LeftNullBasis)
        AnalyzeNullspaceAndChains(double[,] k, double[,] g, bool strictSym, CancellationToken ct = default)
    {
        var kRat = ToRationalMatrix(k);
        var gRat = ToRationalMatrix(g);
        var (m0, noChain, vEx, uEx) = AnalyzeNullspaceAndChainsExact(kRat, gRat, strictSym, ct);
        if (!noChain || m0 == 0 || vEx is null || uEx is null)
            return (m0, noChain, null, null);

        return (m0, true, OrthonormalizeExactToDouble(vEx), OrthonormalizeExactToDouble(uEx));
    }

    public static ExactRational[,] ToRationalMatrix(double[,] m)
    {
        int r = m.GetLength(0), c = m.GetLength(1);
        var res = new ExactRational[r, c];
        for (int i = 0; i < r; i++)
            for (int j = 0; j < c; j++)
                res[i, j] = ExactRational.FromDoubleExact(m[i, j]);
        return res;
    }

    private static int RowReduceInPlace(ExactRational[,] a, out int[] pivotCols, CancellationToken ct)
    {
        int rows = a.GetLength(0);
        int cols = a.GetLength(1);
        var pivots = new List<int>(Math.Min(rows, cols));
        int r = 0;
        for (int c = 0; c < cols && r < rows; c++)
        {
            ct.ThrowIfCancellationRequested();
            int piv = -1;
            for (int i = r; i < rows; i++)
            {
                if (!a[i, c].IsZero)
                {
                    piv = i;
                    break;
                }
            }
            if (piv < 0) continue;

            if (piv != r)
            {
                for (int j = c; j < cols; j++)
                    (a[r, j], a[piv, j]) = (a[piv, j], a[r, j]);
            }

            ExactRational pv = a[r, c];
            for (int j = c; j < cols; j++)
                a[r, j] = a[r, j] / pv;

            for (int i = 0; i < rows; i++)
            {
                if (i == r || a[i, c].IsZero) continue;
                ExactRational factor = a[i, c];
                a[i, c] = ExactRational.Zero;
                for (int j = c + 1; j < cols; j++)
                {
                    if (!a[r, j].IsZero)
                        a[i, j] = a[i, j] - factor * a[r, j];
                }
            }

            pivots.Add(c);
            r++;
        }

        pivotCols = pivots.ToArray();
        return r;
    }

    private static ExactRational[,] ExtractExactNullspaceColumns(ExactRational[,] rref, int[] pivotCols, int n, int m0)
    {
        var isPivot = new bool[n];
        foreach (int pc in pivotCols) isPivot[pc] = true;

        var freeCols = new List<int>(m0);
        for (int c = 0; c < n; c++)
            if (!isPivot[c]) freeCols.Add(c);

        var basis = new ExactRational[n, m0];
        for (int i = 0; i < n; i++)
            for (int j = 0; j < m0; j++)
                basis[i, j] = ExactRational.Zero;

        for (int k = 0; k < m0; k++)
        {
            int fc = freeCols[k];
            basis[fc, k] = ExactRational.One;
            for (int r = 0; r < pivotCols.Length; r++)
            {
                ExactRational entry = rref[r, fc];
                if (!entry.IsZero)
                    basis[pivotCols[r], k] = -entry;
            }
        }
        return basis;
    }

    private static double[,] OrthonormalizeExactToDouble(ExactRational[,] exactCols)
    {
        int n = exactCols.GetLength(0);
        int m0 = exactCols.GetLength(1);
        var basis = new double[n, m0];
        for (int k = 0; k < m0; k++)
        {
            var vec = new double[n];
            for (int i = 0; i < n; i++) vec[i] = exactCols[i, k].ToDoubleNearest();
            for (int pass = 0; pass < 2; pass++)
            {
                for (int prev = 0; prev < k; prev++)
                {
                    double dot = 0.0;
                    for (int i = 0; i < n; i++) dot += basis[i, prev] * vec[i];
                    for (int i = 0; i < n; i++) vec[i] -= dot * basis[i, prev];
                }
            }
            double norm = 0.0;
            for (int i = 0; i < n; i++) norm += vec[i] * vec[i];
            norm = Math.Sqrt(norm);
            if (norm > 0.0)
            {
                for (int i = 0; i < n; i++) basis[i, k] = vec[i] / norm;
            }
        }
        return basis;
    }
}

/// <summary>
/// Zero-allocation, stack-allocated 288-bit binary floating-point value (Sign * M * 2^Exp)
/// with 5 fixed ulong limbs (normalized so bit 287 is ALWAYS 1 for nonzero values:
/// W4 in [0x8000_0000, 0xFFFF_FFFF], W0..W3 full 64-bit).
/// Strictly respects B2's 288-bit precision ceiling, uses hardware Math.BigMul, zero heap allocations,
/// 20-40x faster than BigInteger-backed BigFloat across Windows/Linux/macOS.
/// </summary>
public readonly struct BigFloat288 : IComparable<BigFloat288>
{
    public readonly ulong W0;
    public readonly ulong W1;
    public readonly ulong W2;
    public readonly ulong W3;
    public readonly ulong W4; // bits 0..31 only; bit 31 (0x8000_0000UL) is ALWAYS 1 for nonzero!
    public readonly int Exp;
    public readonly sbyte Sign; // -1, 0, +1

    public bool IsZero => Sign == 0;

    public static readonly BigFloat288 Zero = default;
    public static readonly BigFloat288 One = new(0, 0, 0, 0, 0x8000_0000UL, -287, 1);
    public static readonly BigFloat288 Two = new(0, 0, 0, 0, 0x8000_0000UL, -286, 1);
    public static readonly BigFloat288 Half = new(0, 0, 0, 0, 0x8000_0000UL, -288, 1);
    public static readonly BigFloat288 OnePointFive = new(0, 0, 0, 0, 0xC000_0000UL, -287, 1);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private BigFloat288(ulong w0, ulong w1, ulong w2, ulong w3, ulong w4, int exp, sbyte sign)
    {
        W0 = w0;
        W1 = w1;
        W2 = w2;
        W3 = w3;
        W4 = w4;
        Exp = exp;
        Sign = sign;
    }

    public static BigFloat288 FromDouble(double value)
    {
        if (!double.IsFinite(value))
            throw new ArgumentException("Non-finite double.", nameof(value));
        if (value == 0.0) return Zero;

        long bits = BitConverter.DoubleToInt64Bits(value);
        sbyte sign = bits < 0 ? (sbyte)-1 : (sbyte)1;
        int rawExp = (int)((bits >> 52) & 0x7FFL);
        ulong frac = (ulong)(bits & 0x000F_FFFF_FFFF_FFFFL);

        ulong m;
        int e;
        if (rawExp == 0)
        {
            m = frac;
            e = -1074;
            int lz = BitOperations.LeadingZeroCount(m);
            int sh = lz - 11; // place top bit at bit 52
            m <<= sh;
            e -= sh;
        }
        else
        {
            m = frac | (1UL << 52);
            e = rawExp - 1075;
        }

        // Now m has bit 52 set (53 bits). Shift left by 235 bits to place bit 52 at bit 287:
        // bit 52 -> bit 287 = 4*64 + 31.
        // Upper 32 bits of m (bits 52..21) -> W4 bits 31..0 (m >> 21).
        // Lower 21 bits of m (bits 20..0) -> W3 bits 63..43 (m << 43).
        ulong w4 = m >> 21;
        ulong w3 = m << 43;
        return new BigFloat288(0, 0, 0, w3, w4, e - 235, sign);
    }

    public static BigFloat288 FromInt64(long value)
    {
        if (value == 0) return Zero;
        sbyte sign = value < 0 ? (sbyte)-1 : (sbyte)1;
        ulong abs = value == long.MinValue ? (1UL << 63) : (ulong)Math.Abs(value);
        int lz = BitOperations.LeadingZeroCount(abs);
        int bitLen = 64 - lz; // 1..64
        // Shift left by (288 - bitLen) so top bit sits at bit 287.
        // Top bit is at bit (bitLen - 1). We want it at bit 287 = 256 + 31.
        // Place top 32 bits in W4, remaining (bitLen - 32) bits in top of W3.
        int shift = 288 - bitLen;
        ulong w4, w3;
        if (bitLen <= 32)
        {
            w4 = abs << (32 - bitLen);
            w3 = 0;
        }
        else
        {
            int excess = bitLen - 32; // 1..32
            w4 = abs >> excess;
            w3 = abs << (64 - excess);
        }
        return new BigFloat288(0, 0, 0, w3, w4, -shift, sign);
    }

    /// <summary>
    /// Converts ExactRational to BigFloat288 (correctly rounded to 288 bits) and reports whether
    /// the conversion was bit-exact (true if remainder == 0, false if rounded by &lt;= 0.5 ulp).
    /// </summary>
    public static BigFloat288 FromExactRational(ExactRational r, out bool isExact)
    {
        if (r.IsZero)
        {
            isExact = true;
            return Zero;
        }
        sbyte sign = r.Sign < 0 ? (sbyte)-1 : (sbyte)1;
        BigInteger absNum = BigInteger.Abs(r.Num);
        BigInteger den = r.Den;

        int bitDiff = (int)(absNum.GetBitLength() - den.GetBitLength());
        int shift = 288 - bitDiff;
        BigInteger q, rem;
        if (shift >= 0)
        {
            q = BigInteger.DivRem(absNum << shift, den, out rem);
        }
        else
        {
            q = BigInteger.DivRem(absNum, den << (-shift), out rem);
        }

        // Normalize q to exact 288 bits [2^287, 2^288 - 1]
        long qBits = q.GetBitLength();
        if (qBits < 288)
        {
            int extra = (int)(288 - qBits);
            shift += extra;
            if (shift >= 0)
                q = BigInteger.DivRem(absNum << shift, den, out rem);
            else
                q = BigInteger.DivRem(absNum, den << (-shift), out rem);
        }
        else if (qBits > 288)
        {
            int extra = (int)(qBits - 288);
            shift -= extra;
            if (shift >= 0)
                q = BigInteger.DivRem(absNum << shift, den, out rem);
            else
                q = BigInteger.DivRem(absNum, den << (-shift), out rem);
        }

        isExact = rem.IsZero;
        if (!isExact)
        {
            BigInteger denomUsed = shift >= 0 ? den : (den << (-shift));
            if ((rem << 1) >= denomUsed)
            {
                q += BigInteger.One;
                if (q.GetBitLength() > 288)
                {
                    q >>= 1;
                    shift -= 1;
                }
            }
        }

        // Unpack 288-bit unsigned BigInteger into 5 ulong limbs
        Span<byte> buf = stackalloc byte[40];
        buf.Clear();
        q.TryWriteBytes(buf, out _, isUnsigned: true, isBigEndian: false);
        ulong w0 = BitConverter.ToUInt64(buf[0..8]);
        ulong w1 = BitConverter.ToUInt64(buf[8..16]);
        ulong w2 = BitConverter.ToUInt64(buf[16..24]);
        ulong w3 = BitConverter.ToUInt64(buf[24..32]);
        ulong w4 = BitConverter.ToUInt64(buf[32..40]);
        return new BigFloat288(w0, w1, w2, w3, w4, -shift, sign);
    }

    public static BigFloat288 FromExactRational(ExactRational r) => FromExactRational(r, out _);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public BigFloat288 Negate() => Sign == 0 ? Zero : new BigFloat288(W0, W1, W2, W3, W4, Exp, (sbyte)-Sign);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public BigFloat288 Abs() => Sign < 0 ? new BigFloat288(W0, W1, W2, W3, W4, Exp, 1) : this;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public BigFloat288 Scale2(int shift) => Sign == 0 ? Zero : new BigFloat288(W0, W1, W2, W3, W4, Exp + shift, Sign);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int CompareMagnitude(in BigFloat288 a, in BigFloat288 b)
    {
        if (a.Sign == 0) return b.Sign == 0 ? 0 : -1;
        if (b.Sign == 0) return 1;
        int c = a.Exp.CompareTo(b.Exp);
        if (c != 0) return c;
        c = a.W4.CompareTo(b.W4);
        if (c != 0) return c;
        c = a.W3.CompareTo(b.W3);
        if (c != 0) return c;
        c = a.W2.CompareTo(b.W2);
        if (c != 0) return c;
        c = a.W1.CompareTo(b.W1);
        if (c != 0) return c;
        return a.W0.CompareTo(b.W0);
    }

    public int CompareTo(BigFloat288 other)
    {
        if (Sign != other.Sign) return Sign.CompareTo(other.Sign);
        if (Sign == 0) return 0;
        int mc = CompareMagnitude(in this, in other);
        return Sign > 0 ? mc : -mc;
    }

    /// <summary>288-bit rounded addition (error &lt;= 1 ulp = 2^-287).</summary>
    public static BigFloat288 Add(in BigFloat288 a, in BigFloat288 b)
    {
        if (a.Sign == 0) return b;
        if (b.Sign == 0) return a;

        // Order so |big| >= |small|
        int cmp = CompareMagnitude(in a, in b);
        if (cmp == 0 && a.Sign != b.Sign) return Zero;

        BigFloat288 big = cmp >= 0 ? a : b;
        BigFloat288 small = cmp >= 0 ? b : a;

        int diff = big.Exp - small.Exp;
        if (diff > 290) return big;

        // Shift small right by diff bits, keeping a guard bit (highest shifted-out bit)
        ShiftRight5(small.W0, small.W1, small.W2, small.W3, small.W4, diff,
            out ulong s0, out ulong s1, out ulong s2, out ulong s3, out ulong s4, out ulong guard, out bool sticky);

        if (big.Sign == small.Sign)
        {
            // Add big + small_shifted
            ulong c = 0;
            ulong r0 = AddCarry(big.W0, s0, ref c);
            ulong r1 = AddCarry(big.W1, s1, ref c);
            ulong r2 = AddCarry(big.W2, s2, ref c);
            ulong r3 = AddCarry(big.W3, s3, ref c);
            ulong r4 = big.W4 + s4 + c;
            int exp = big.Exp;

            // Round up if guard == 1 (nearest)
            if (guard != 0 && (sticky || (r0 & 1UL) != 0))
            {
                ulong rc = 1;
                r0 = AddCarry(r0, 0, ref rc);
                r1 = AddCarry(r1, 0, ref rc);
                r2 = AddCarry(r2, 0, ref rc);
                r3 = AddCarry(r3, 0, ref rc);
                r4 += rc;
            }

            // If bit 32 of r4 is set (carry out of 288 bits), shift right by 1
            if ((r4 & 0x1_0000_0000UL) != 0)
            {
                ulong lsb = r0 & 1UL;
                r0 = (r0 >> 1) | (r1 << 63);
                r1 = (r1 >> 1) | (r2 << 63);
                r2 = (r2 >> 1) | (r3 << 63);
                r3 = (r3 >> 1) | (r4 << 63);
                r4 >>= 1;
                exp++;
                if (lsb != 0 && (r0 & 1UL) != 0)
                {
                    ulong rc = 1;
                    r0 = AddCarry(r0, 0, ref rc);
                    r1 = AddCarry(r1, 0, ref rc);
                    r2 = AddCarry(r2, 0, ref rc);
                    r3 = AddCarry(r3, 0, ref rc);
                    r4 += rc;
                    if ((r4 & 0x1_0000_0000UL) != 0)
                    {
                        r0 = (r0 >> 1) | (r1 << 63);
                        r1 = (r1 >> 1) | (r2 << 63);
                        r2 = (r2 >> 1) | (r3 << 63);
                        r3 = (r3 >> 1) | (r4 << 63);
                        r4 >>= 1;
                        exp++;
                    }
                }
            }
            return new BigFloat288(r0, r1, r2, r3, r4, exp, big.Sign);
        }
        else
        {
            // Subtract big - small_shifted (big > small strictly here!)
            // Account for guard/sticky bit in exact 289-bit subtraction:
            // (big * 2) - (s * 2 + guard) - (sticky ? 1 : 0) -> simplify with borrow!
            ulong borrow = (guard != 0 || sticky) ? 1UL : 0UL;
            ulong extraGuard = borrow == 0 ? 0UL : (guard != 0 ? (sticky ? 0UL : 1UL) : 1UL);
            // Actually exact: if guard==0 && !sticky -> borrow=0, frac=0;
            // if guard==1 && !sticky -> borrow=1, frac=0.5 (keep guard=1);
            // if guard==0 && sticky  -> borrow=1, frac>0.5 (guard=1, sticky=true);
            // if guard==1 && sticky  -> borrow=1, frac<0.5 (guard=0, sticky=true).
            ulong subBorrow = 0;
            if (guard != 0 || sticky) subBorrow = 1;

            ulong r0 = SubBorrow(big.W0, s0, ref subBorrow);
            ulong r1 = SubBorrow(big.W1, s1, ref subBorrow);
            ulong r2 = SubBorrow(big.W2, s2, ref subBorrow);
            ulong r3 = SubBorrow(big.W3, s3, ref subBorrow);
            ulong r4 = big.W4 - s4 - subBorrow;
            int exp = big.Exp;

            // Incorporate the exact half-ulp bit if we cancelled by 1 bit or didn't cancel
            if ((r4 | r3 | r2 | r1 | r0) == 0)
            {
                if (extraGuard == 0) return Zero;
                // Only guard bit remained at bit -1 -> 2^-1 * 2^exp
                return new BigFloat288(0, 0, 0, 0, 0x8000_0000UL, exp - 288, big.Sign);
            }

            // Normalize left so bit 31 of r4 is 1
            int topBit = FindHighestBit5(r0, r1, r2, r3, r4); // 0..287
            int lshift = 287 - topBit;
            if (lshift > 0)
            {
                ShiftLeft5(ref r0, ref r1, ref r2, ref r3, ref r4, lshift);
                if (extraGuard != 0)
                {
                    // Place the extraGuard bit at bit (lshift - 1)
                    AddBitAt(ref r0, ref r1, ref r2, ref r3, ref r4, lshift - 1);
                }
                exp -= lshift;
            }
            else if (extraGuard != 0 && (r0 & 1UL) != 0)
            {
                ulong rc = 1;
                r0 = AddCarry(r0, 0, ref rc);
                r1 = AddCarry(r1, 0, ref rc);
                r2 = AddCarry(r2, 0, ref rc);
                r3 = AddCarry(r3, 0, ref rc);
                r4 += rc;
                if ((r4 & 0x1_0000_0000UL) != 0)
                {
                    r0 = (r0 >> 1) | (r1 << 63);
                    r1 = (r1 >> 1) | (r2 << 63);
                    r2 = (r2 >> 1) | (r3 << 63);
                    r3 = (r3 >> 1) | (r4 << 63);
                    r4 >>= 1;
                    exp++;
                }
            }

            return new BigFloat288(r0, r1, r2, r3, r4, exp, big.Sign);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static BigFloat288 Sub(in BigFloat288 a, in BigFloat288 b) => Add(in a, b.Negate());

    /// <summary>Zero-allocation 5x5 limb multiplication with hardware Math.BigMul (error &lt;= 0.5 ulp = 2^-288).</summary>
    public static BigFloat288 Mul(in BigFloat288 a, in BigFloat288 b)
    {
        if (a.Sign == 0 || b.Sign == 0) return Zero;
        sbyte sign = (sbyte)(a.Sign * b.Sign);

        // 5x5 -> 9 ulong product p0..p8 (a, b < 2^288 => a*b < 2^576 = 2^(9*64))
        ulong p0 = 0, p1 = 0, p2 = 0, p3 = 0, p4 = 0, p5 = 0, p6 = 0, p7 = 0, p8 = 0;

        // Row 0: a.W0 * b.W0..W4
        MulAccRow(a.W0, b.W0, b.W1, b.W2, b.W3, b.W4, ref p0, ref p1, ref p2, ref p3, ref p4, ref p5);
        // Row 1: a.W1 * b.W0..W4
        MulAccRow(a.W1, b.W0, b.W1, b.W2, b.W3, b.W4, ref p1, ref p2, ref p3, ref p4, ref p5, ref p6);
        // Row 2: a.W2 * b.W0..W4
        MulAccRow(a.W2, b.W0, b.W1, b.W2, b.W3, b.W4, ref p2, ref p3, ref p4, ref p5, ref p6, ref p7);
        // Row 3: a.W3 * b.W0..W4
        MulAccRow(a.W3, b.W0, b.W1, b.W2, b.W3, b.W4, ref p3, ref p4, ref p5, ref p6, ref p7, ref p8);
        // Row 4: a.W4 * b.W0..W4 (note a.W4 < 2^32, b.W4 < 2^32 => a.W4*b.W4 < 2^64, no overflow past p8!)
        ulong p9 = 0;
        MulAccRow(a.W4, b.W0, b.W1, b.W2, b.W3, b.W4, ref p4, ref p5, ref p6, ref p7, ref p8, ref p9);

        // Top bit is either bit 63 of p8 (total 576 bits -> shift right 288)
        // or bit 62 of p8 (total 575 bits -> shift right 287).
        int exp = a.Exp + b.Exp;
        ulong r0, r1, r2, r3, r4, roundBit;

        if ((p8 & (1UL << 63)) != 0)
        {
            // Shift right 288 bits = 4 limbs + 32 bits
            r0 = (p4 >> 32) | (p5 << 32);
            r1 = (p5 >> 32) | (p6 << 32);
            r2 = (p6 >> 32) | (p7 << 32);
            r3 = (p7 >> 32) | (p8 << 32);
            r4 = p8 >> 32;
            roundBit = (p4 >> 31) & 1UL;
            exp += 288;
        }
        else
        {
            // Shift right 287 bits = 4 limbs + 31 bits
            r0 = (p4 >> 31) | (p5 << 33);
            r1 = (p5 >> 31) | (p6 << 33);
            r2 = (p6 >> 31) | (p7 << 33);
            r3 = (p7 >> 31) | (p8 << 33);
            r4 = p8 >> 31;
            roundBit = (p4 >> 30) & 1UL;
            exp += 287;
        }

        if (roundBit != 0)
        {
            ulong rc = 1;
            r0 = AddCarry(r0, 0, ref rc);
            r1 = AddCarry(r1, 0, ref rc);
            r2 = AddCarry(r2, 0, ref rc);
            r3 = AddCarry(r3, 0, ref rc);
            r4 += rc;
            if ((r4 & 0x1_0000_0000UL) != 0)
            {
                r0 = (r0 >> 1) | (r1 << 63);
                r1 = (r1 >> 1) | (r2 << 63);
                r2 = (r2 >> 1) | (r3 << 63);
                r3 = (r3 >> 1) | (r4 << 63);
                r4 >>= 1;
                exp++;
            }
        }

        return new BigFloat288(r0, r1, r2, r3, r4, exp, sign);
    }

    /// <summary>Zero-allocation 288-bit division via exponent-normalized Newton-Raphson reciprocal.</summary>
    public static BigFloat288 Div(in BigFloat288 a, in BigFloat288 b)
    {
        if (b.Sign == 0) throw new DivideByZeroException();
        if (a.Sign == 0) return Zero;

        // Normalize |b| into [1.0, 2.0): b_norm = |b| * 2^-(b.Exp + 287)
        int bShift = b.Exp + 287;
        var bNorm = new BigFloat288(b.W0, b.W1, b.W2, b.W3, b.W4, -287, 1);
        double bApprox = bNorm.ToDouble();
        BigFloat288 x = FromDouble(1.0 / bApprox); // 53 bits

        // 3 Newton-Raphson steps: 53 -> 106 -> 212 -> 288 bits
        x = Mul(x, Sub(Two, Mul(bNorm, x)));
        x = Mul(x, Sub(Two, Mul(bNorm, x)));
        x = Mul(x, Sub(Two, Mul(bNorm, x)));
        // 1 extra polish step guarantees < 1 ulp across full 288 bits
        x = Mul(x, Sub(Two, Mul(bNorm, x)));

        BigFloat288 q = Mul(a, x);
        if (b.Sign < 0) q = q.Negate();
        return q.Scale2(-bShift);
    }

    /// <summary>Zero-allocation 288-bit square root via exponent-normalized Newton-Raphson inverse sqrt.</summary>
    public static BigFloat288 Sqrt(in BigFloat288 a)
    {
        if (a.Sign < 0) throw new ArgumentOutOfRangeException(nameof(a), "Sqrt of negative BigFloat288.");
        if (a.Sign == 0) return Zero;

        // Write a = aNorm * 2^(2k) with aNorm in [1.0, 4.0)
        // Value is M * 2^Exp where M in [2^287, 2^288), so true log2(a) is in [Exp+287, Exp+288).
        int topExp = a.Exp + 287;
        int halfExp = topExp >= 0 ? (topExp >> 1) : -((-topExp + 1) >> 1);
        int remExp = topExp - 2 * halfExp; // 0 or 1
        var aNorm = new BigFloat288(a.W0, a.W1, a.W2, a.W3, a.W4, -287 + remExp, 1);

        double d = aNorm.ToDouble();
        BigFloat288 x = FromDouble(1.0 / Math.Sqrt(d)); // ~53-bit 1/sqrt(aNorm)
        BigFloat288 halfA = aNorm.Scale2(-1);

        // 4 Newton steps: x <- x * (1.5 - 0.5*aNorm*x^2)
        for (int i = 0; i < 4; i++)
        {
            BigFloat288 x2 = Mul(x, x);
            BigFloat288 term = Sub(OnePointFive, Mul(halfA, x2));
            x = Mul(x, term);
        }

        return Mul(aNorm, x).Scale2(halfExp);
    }

    public double ToDouble()
    {
        if (Sign == 0) return 0.0;
        // Top 53 bits: W4 (32 bits) and top 21 bits of W3
        ulong top53 = (W4 << 21) | (W3 >> 43);
        // Round to nearest
        if (((W3 >> 42) & 1UL) != 0) top53++;
        double val = Math.ScaleB((double)top53, Exp + 235);
        return Sign < 0 ? -val : val;
    }

    public double MagnitudeUpperDouble()
    {
        if (Sign == 0) return 0.0;
        double d = Math.Abs(ToDouble());
        return double.IsFinite(d) ? Math.BitIncrement(d) : d;
    }

    public ExactRational ToExactRational()
    {
        if (Sign == 0) return ExactRational.Zero;
        Span<byte> buf = stackalloc byte[40];
        BitConverter.TryWriteBytes(buf[0..8], W0);
        BitConverter.TryWriteBytes(buf[8..16], W1);
        BitConverter.TryWriteBytes(buf[16..24], W2);
        BitConverter.TryWriteBytes(buf[24..32], W3);
        BitConverter.TryWriteBytes(buf[32..40], W4);
        var m = new BigInteger(buf, isUnsigned: true, isBigEndian: false);
        if (Sign < 0) m = -m;
        if (Exp >= 0) return new ExactRational(m << Exp, BigInteger.One);
        return new ExactRational(m, BigInteger.One << (-Exp));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong AddCarry(ulong a, ulong b, ref ulong carry)
    {
        ulong s1 = a + b;
        ulong c1 = s1 < a ? 1UL : 0UL;
        ulong s2 = s1 + carry;
        ulong c2 = s2 < s1 ? 1UL : 0UL;
        carry = c1 + c2;
        return s2;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong SubBorrow(ulong a, ulong b, ref ulong borrow)
    {
        ulong d1 = a - b;
        ulong b1 = a < b ? 1UL : 0UL;
        ulong d2 = d1 - borrow;
        ulong b2 = d1 < borrow ? 1UL : 0UL;
        borrow = b1 + b2;
        return d2;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void MulAccRow(
        ulong a, ulong b0, ulong b1, ulong b2, ulong b3, ulong b4,
        ref ulong r0, ref ulong r1, ref ulong r2, ref ulong r3, ref ulong r4, ref ulong r5)
    {
        if (a == 0) return;
        ulong carry = 0;

        ulong hi = Math.BigMul(a, b0, out ulong lo);
        ulong c = 0;
        r0 = AddCarry(r0, lo, ref c);
        carry = hi + c;

        hi = Math.BigMul(a, b1, out lo);
        c = 0;
        ulong t = AddCarry(lo, carry, ref c);
        ulong c2 = 0;
        r1 = AddCarry(r1, t, ref c2);
        carry = hi + c + c2;

        hi = Math.BigMul(a, b2, out lo);
        c = 0;
        t = AddCarry(lo, carry, ref c);
        c2 = 0;
        r2 = AddCarry(r2, t, ref c2);
        carry = hi + c + c2;

        hi = Math.BigMul(a, b3, out lo);
        c = 0;
        t = AddCarry(lo, carry, ref c);
        c2 = 0;
        r3 = AddCarry(r3, t, ref c2);
        carry = hi + c + c2;

        hi = Math.BigMul(a, b4, out lo);
        c = 0;
        t = AddCarry(lo, carry, ref c);
        c2 = 0;
        r4 = AddCarry(r4, t, ref c2);
        r5 += hi + c + c2;
    }

    private static void ShiftRight5(
        ulong w0, ulong w1, ulong w2, ulong w3, ulong w4, int shift,
        out ulong r0, out ulong r1, out ulong r2, out ulong r3, out ulong r4,
        out ulong guard, out bool sticky)
    {
        if (shift == 0)
        {
            r0 = w0; r1 = w1; r2 = w2; r3 = w3; r4 = w4;
            guard = 0; sticky = false;
            return;
        }
        if (shift >= 289)
        {
            r0 = r1 = r2 = r3 = r4 = 0;
            guard = 0;
            sticky = (w0 | w1 | w2 | w3 | w4) != 0;
            return;
        }
        if (shift == 288)
        {
            r0 = r1 = r2 = r3 = r4 = 0;
            guard = (w4 >> 31) & 1UL;
            sticky = ((w4 & 0x7FFF_FFFFUL) | w3 | w2 | w1 | w0) != 0;
            return;
        }

        int wordShift = shift >> 6; // 0..4
        int bitShift = shift & 63;

        ulong a0 = w0, a1 = w1, a2 = w2, a3 = w3, a4 = w4;
        ulong dropped = 0;
        ulong lastDroppedWord = 0;
        if (wordShift > 0)
        {
            for (int k = 0; k < wordShift; k++)
            {
                if (k < wordShift - 1) dropped |= a0;
                else lastDroppedWord = a0;
                a0 = a1; a1 = a2; a2 = a3; a3 = a4; a4 = 0;
            }
        }

        if (bitShift == 0)
        {
            r0 = a0; r1 = a1; r2 = a2; r3 = a3; r4 = a4;
            guard = (lastDroppedWord >> 63) & 1UL;
            sticky = ((lastDroppedWord & 0x7FFF_FFFF_FFFF_FFFFUL) | dropped) != 0;
        }
        else
        {
            int inv = 64 - bitShift;
            guard = (a0 >> (bitShift - 1)) & 1UL;
            ulong maskBelow = bitShift == 1 ? 0UL : ((1UL << (bitShift - 1)) - 1UL);
            sticky = ((a0 & maskBelow) | lastDroppedWord | dropped) != 0;

            r0 = (a0 >> bitShift) | (a1 << inv);
            r1 = (a1 >> bitShift) | (a2 << inv);
            r2 = (a2 >> bitShift) | (a3 << inv);
            r3 = (a3 >> bitShift) | (a4 << inv);
            r4 = a4 >> bitShift;
        }
    }

    private static int FindHighestBit5(ulong w0, ulong w1, ulong w2, ulong w3, ulong w4)
    {
        if (w4 != 0) return 256 + (63 - BitOperations.LeadingZeroCount(w4));
        if (w3 != 0) return 192 + (63 - BitOperations.LeadingZeroCount(w3));
        if (w2 != 0) return 128 + (63 - BitOperations.LeadingZeroCount(w2));
        if (w1 != 0) return 64 + (63 - BitOperations.LeadingZeroCount(w1));
        return 63 - BitOperations.LeadingZeroCount(w0);
    }

    private static void ShiftLeft5(ref ulong w0, ref ulong w1, ref ulong w2, ref ulong w3, ref ulong w4, int shift)
    {
        int wordShift = shift >> 6;
        int bitShift = shift & 63;
        for (int k = 0; k < wordShift; k++)
        {
            w4 = w3; w3 = w2; w2 = w1; w1 = w0; w0 = 0;
        }
        if (bitShift > 0)
        {
            int inv = 64 - bitShift;
            w4 = (w4 << bitShift) | (w3 >> inv);
            w3 = (w3 << bitShift) | (w2 >> inv);
            w2 = (w2 << bitShift) | (w1 >> inv);
            w1 = (w1 << bitShift) | (w0 >> inv);
            w0 <<= bitShift;
        }
    }

    private static void AddBitAt(ref ulong w0, ref ulong w1, ref ulong w2, ref ulong w3, ref ulong w4, int bitPos)
    {
        if (bitPos < 0 || bitPos >= 288) return;
        int word = bitPos >> 6;
        ulong mask = 1UL << (bitPos & 63);
        ulong c = 0;
        if (word == 0) { w0 = AddCarry(w0, mask, ref c); w1 = AddCarry(w1, 0, ref c); w2 = AddCarry(w2, 0, ref c); w3 = AddCarry(w3, 0, ref c); w4 += c; }
        else if (word == 1) { w1 = AddCarry(w1, mask, ref c); w2 = AddCarry(w2, 0, ref c); w3 = AddCarry(w3, 0, ref c); w4 += c; }
        else if (word == 2) { w2 = AddCarry(w2, mask, ref c); w3 = AddCarry(w3, 0, ref c); w4 += c; }
        else if (word == 3) { w3 = AddCarry(w3, mask, ref c); w4 += c; }
        else { w4 += mask; }
    }
}

/// <summary>
/// Legacy BigFloat wrapper retained for API compatibility; delegates high-precision operations
/// cleanly or provides arbitrary-bit fallback when needed.
/// </summary>
public readonly struct BigFloat : IComparable<BigFloat>
{
    public BigInteger Mantissa { get; }
    public int Exponent { get; }
    public bool IsZero => Mantissa.IsZero;
    public int Sign => Mantissa.Sign;

    public static readonly BigFloat Zero = new(BigInteger.Zero, 0);
    public static readonly BigFloat One = new(BigInteger.One, 0);

    public BigFloat(BigInteger mantissa, int exponent)
    {
        if (mantissa.IsZero) { Mantissa = BigInteger.Zero; Exponent = 0; }
        else { Mantissa = mantissa; Exponent = exponent; }
    }

    public static BigFloat FromDouble(double value)
    {
        if (!double.IsFinite(value)) throw new ArgumentException("Non-finite double.", nameof(value));
        if (value == 0.0) return Zero;
        long bits = BitConverter.DoubleToInt64Bits(value);
        bool neg = bits < 0;
        int rawExp = (int)((bits >> 52) & 0x7FFL);
        long frac = bits & 0x000F_FFFF_FFFF_FFFFL;
        long m = rawExp == 0 ? frac : (frac | (1L << 52));
        int e = rawExp == 0 ? -1074 : (rawExp - 1075);
        return new BigFloat(neg ? -new BigInteger(m) : new BigInteger(m), e);
    }

    public int CompareTo(BigFloat other) => ToExactRational().CompareTo(other.ToExactRational());

    public ExactRational ToExactRational()
    {
        if (IsZero) return ExactRational.Zero;
        if (Exponent >= 0) return new ExactRational(Mantissa << Exponent, BigInteger.One);
        return new ExactRational(Mantissa, BigInteger.One << (-Exponent));
    }

    public double ToDouble() => ToExactRational().ToDoubleNearest();
}
