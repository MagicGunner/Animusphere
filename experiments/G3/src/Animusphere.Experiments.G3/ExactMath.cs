using System.Numerics;

namespace Animusphere.Experiments.G3;

/// <summary>
/// Exact arbitrary-precision rational number backed by System.Numerics.BigInteger (zero external deps).
/// Used for exact binary64 conversion, exact 1e-12 floor comparison, exact 1e-6 cluster boundary separation
/// (fixing docs/reviews/alpha2/boundary.py), and exact small-block rational rank/nullspace/chain certification.
/// </summary>
public readonly struct ExactRational : IComparable<ExactRational>, IEquatable<ExactRational>
{
    public BigInteger Num { get; }
    public BigInteger Den { get; }

    public static readonly ExactRational Zero = new(BigInteger.Zero, BigInteger.One, normalized: true);
    public static readonly ExactRational One = new(BigInteger.One, BigInteger.One, normalized: true);
    public static readonly ExactRational FloorThreshold = new(BigInteger.One, BigInteger.Pow(10, 12), normalized: true);
    public static readonly ExactRational ClusterGapThreshold = new(BigInteger.One, BigInteger.Pow(10, 6), normalized: true);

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
        // Scale numerator/denominator into double range cleanly using bit lengths.
        int sign = Num.Sign;
        BigInteger absNum = BigInteger.Abs(Num);
        int shift = (int)absNum.GetBitLength() - (int)Den.GetBitLength() - 60;
        BigInteger q;
        if (shift >= 0)
        {
            q = absNum / (Den << shift);
        }
        else
        {
            q = (absNum << (-shift)) / Den;
        }
        double val = Math.ScaleB((double)q, shift);
        return sign < 0 ? -val : val;
    }

    public double ToDoubleDown()
    {
        double d = ToDoubleNearest();
        if (!double.IsFinite(d)) return d;
        while (FromDoubleExact(d) > this)
        {
            d = Math.BitDecrement(d);
            if (!double.IsFinite(d)) return d;
        }
        return d;
    }

    public double ToDoubleUp()
    {
        double d = ToDoubleNearest();
        if (!double.IsFinite(d)) return d;
        while (FromDoubleExact(d) < this)
        {
            d = Math.BitIncrement(d);
            if (!double.IsFinite(d)) return d;
        }
        return d;
    }

    public override string ToString()
    {
        string s = Den.IsOne ? Num.ToString() : $"{Num}/{Den}";
        return s.Length <= 80 ? s : $"{s[..36]}...({s.Length} chars)...{s[^20..]}";
    }
}

/// <summary>
/// Rigorous outward-rounded exact rational interval [Lo, Hi].
/// Eliminates floating-point rounding truncation at cluster boundaries (docs/reviews/alpha2/boundary.py).
/// </summary>
public readonly record struct ExactInterval(ExactRational Lo, ExactRational Hi)
{
    public static ExactInterval FromPoint(ExactRational x) => new(x, x);

    public static ExactInterval FromDoublesOutward(double lo, double hi)
    {
        if (lo > hi) (lo, hi) = (hi, lo);
        return new ExactInterval(ExactRational.FromDoubleExact(lo), ExactRational.FromDoubleExact(hi));
    }

    /// <summary>
    /// Computes strict outward enclosure of 2^expShift / [muLo, muHi] when 0 is not in [muLo, muHi].
    /// </summary>
    public static ExactInterval ReciprocalScaled(ExactInterval mu, int expShift)
    {
        if (mu.Lo <= ExactRational.Zero && mu.Hi >= ExactRational.Zero)
            throw new ArithmeticException("Cannot invert interval containing zero.");
        ExactRational a = mu.Hi.Reciprocal().ScaleByPowerOfTwo(expShift);
        ExactRational b = mu.Lo.Reciprocal().ScaleByPowerOfTwo(expShift);
        return a <= b ? new ExactInterval(a, b) : new ExactInterval(b, a);
    }

    public bool Overlaps(ExactInterval other) => Lo <= other.Hi && other.Lo <= Hi;

    public ExactInterval Union(ExactInterval other) =>
        new(Lo <= other.Lo ? Lo : other.Lo, Hi >= other.Hi ? Hi : other.Hi);

    /// <summary>
    /// Exact proof that even the closest endpoints exceed gap * largest:
    /// (next.Lo - cur.Hi) > gap * next.Hi   (all positive).
    /// </summary>
    public static bool DefinitelySeparated(ExactInterval cur, ExactInterval next, ExactRational gap)
    {
        if (next.Lo <= cur.Hi) return false;
        return (next.Lo - cur.Hi) > gap * next.Hi;
    }

    /// <summary>
    /// Exact proof that even the farthest endpoints are within gap * smallest:
    /// (next.Hi - cur.Lo) <= gap * next.Lo   (matches |lam_i - lam_{i-1}| <= gap * max(lam_i, lam_{i-1})).
    /// </summary>
    public static bool DefinitelySameCluster(ExactInterval cur, ExactInterval next, ExactRational gap)
    {
        if (cur.Lo <= ExactRational.Zero || next.Lo <= ExactRational.Zero) return false;
        ExactRational maxDiff = next.Hi - cur.Lo;
        if (maxDiff <= ExactRational.Zero) return true;
        return maxDiff <= gap * next.Lo;
    }
}

/// <summary>
/// Exact rational linear algebra over Q for small blocks (n &lt;= 32):
/// exact rank, exact nullspace basis, common nullspace detection, and defective infinite Jordan chain check.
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
    /// Verifies exact nullity m0 = n - rank_Q(G) and checks for defective infinite Jordan chains
    /// using the chain matrix H = [[G, K], [0, G]]: no defective infinite chain iff rank_Q(H) == n + rank_Q(G).
    /// Also computes exact rational right &amp; left nullspace bases converted to orthonormalized binary64 columns.
    /// </summary>
    public static (int Nullity, bool NoDefectiveChain, double[,]? RightNullBasis, double[,]? LeftNullBasis)
        AnalyzeNullspaceAndChains(double[,] k, double[,] g, bool strictSym, CancellationToken ct = default)
    {
        int n = g.GetLength(0);
        var gRat = ToRationalMatrix(g);
        int rankG = RowReduceInPlace(gRat, out int[] pivotColsR, ct);
        int m0 = n - rankG;

        if (m0 == 0)
        {
            return (0, true, null, null);
        }

        // For non-strictly-symmetric blocks, explicitly verify absence of defective infinite chains.
        if (!strictSym)
        {
            var h = new double[2 * n, 2 * n];
            for (int i = 0; i < n; i++)
            {
                for (int j = 0; j < n; j++)
                {
                    h[i, j] = g[i, j];
                    h[i, n + j] = k[i, j];
                    h[n + i, n + j] = g[i, j];
                }
            }
            int rankH = Rank(h, ct);
            if (rankH != n + rankG)
            {
                return (m0, false, null, null);
            }
        }

        double[,] vNull = ExtractNullspaceColumns(gRat, pivotColsR, n, m0);
        double[,] uNull;
        if (strictSym)
        {
            uNull = (double[,])vNull.Clone();
        }
        else
        {
            var gtRat = ToRationalMatrixTranspose(g);
            int rankGt = RowReduceInPlace(gtRat, out int[] pivotColsL, ct);
            if (rankGt != rankG)
            {
                return (m0, false, null, null);
            }
            uNull = ExtractNullspaceColumns(gtRat, pivotColsL, n, m0);
        }

        return (m0, true, vNull, uNull);
    }

    private static ExactRational[,] ToRationalMatrix(double[,] m)
    {
        int r = m.GetLength(0), c = m.GetLength(1);
        var res = new ExactRational[r, c];
        for (int i = 0; i < r; i++)
            for (int j = 0; j < c; j++)
                res[i, j] = ExactRational.FromDoubleExact(m[i, j]);
        return res;
    }

    private static ExactRational[,] ToRationalMatrixTranspose(double[,] m)
    {
        int r = m.GetLength(0), c = m.GetLength(1);
        var res = new ExactRational[c, r];
        for (int i = 0; i < r; i++)
            for (int j = 0; j < c; j++)
                res[j, i] = ExactRational.FromDoubleExact(m[i, j]);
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
                {
                    (a[r, j], a[piv, j]) = (a[piv, j], a[r, j]);
                }
            }

            ExactRational pv = a[r, c];
            for (int j = c; j < cols; j++)
            {
                a[r, j] = a[r, j] / pv;
            }

            for (int i = 0; i < rows; i++)
            {
                if (i == r || a[i, c].IsZero) continue;
                ExactRational factor = a[i, c];
                a[i, c] = ExactRational.Zero;
                for (int j = c + 1; j < cols; j++)
                {
                    if (!a[r, j].IsZero)
                    {
                        a[i, j] = a[i, j] - factor * a[r, j];
                    }
                }
            }

            pivots.Add(c);
            r++;
        }

        pivotCols = pivots.ToArray();
        return r;
    }

    private static double[,] ExtractNullspaceColumns(ExactRational[,] rref, int[] pivotCols, int n, int m0)
    {
        var isPivot = new bool[n];
        foreach (int pc in pivotCols) isPivot[pc] = true;

        var freeCols = new List<int>(m0);
        for (int c = 0; c < n; c++)
        {
            if (!isPivot[c]) freeCols.Add(c);
        }

        var basis = new double[n, m0];
        for (int k = 0; k < m0; k++)
        {
            int fc = freeCols[k];
            var vec = new double[n];
            vec[fc] = 1.0;
            for (int r = 0; r < pivotCols.Length; r++)
            {
                ExactRational entry = rref[r, fc];
                if (!entry.IsZero)
                {
                    vec[pivotCols[r]] = (-entry).ToDoubleNearest();
                }
            }
            // Modified Gram-Schmidt orthonormalization for clean conditioning.
            for (int prev = 0; prev < k; prev++)
            {
                double dot = 0.0;
                for (int i = 0; i < n; i++) dot += basis[i, prev] * vec[i];
                for (int i = 0; i < n; i++) vec[i] -= dot * basis[i, prev];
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
/// High-precision binary floating-point value (mantissa * 2^exp) at configurable precision (up to 288 bits)
/// backed by System.Numerics.BigInteger. Zero external dependencies, 100% offline across all RIDs.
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
        if (mantissa.IsZero)
        {
            Mantissa = BigInteger.Zero;
            Exponent = 0;
        }
        else
        {
            Mantissa = mantissa;
            Exponent = exponent;
        }
    }

    public static BigFloat FromDouble(double value)
    {
        if (!double.IsFinite(value))
            throw new ArgumentException("Non-finite double.", nameof(value));
        if (value == 0.0) return Zero;
        long bits = BitConverter.DoubleToInt64Bits(value);
        bool neg = bits < 0;
        int rawExp = (int)((bits >> 52) & 0x7FFL);
        long frac = bits & 0x000F_FFFF_FFFF_FFFFL;
        long m = rawExp == 0 ? frac : (frac | (1L << 52));
        int e = rawExp == 0 ? -1074 : (rawExp - 1075);
        return new BigFloat(neg ? -new BigInteger(m) : new BigInteger(m), e);
    }

    public static BigFloat Round(BigInteger mantissa, int exponent, int precBits)
    {
        if (mantissa.IsZero) return Zero;
        int sign = mantissa.Sign;
        BigInteger abs = BigInteger.Abs(mantissa);
        long bits = abs.GetBitLength();
        if (bits > precBits)
        {
            int shift = (int)(bits - precBits);
            BigInteger half = BigInteger.One << (shift - 1);
            abs = (abs + half) >> shift;
            exponent += shift;
        }
        return new BigFloat(sign < 0 ? -abs : abs, exponent);
    }

    public BigFloat Negate() => new(-Mantissa, Exponent);
    public BigFloat Abs() => Mantissa.Sign < 0 ? new BigFloat(-Mantissa, Exponent) : this;
    public BigFloat Scale2(int shift) => IsZero ? Zero : new BigFloat(Mantissa, Exponent + shift);

    public static BigFloat Add(BigFloat a, BigFloat b, int precBits)
    {
        if (a.IsZero) return Round(b.Mantissa, b.Exponent, precBits);
        if (b.IsZero) return Round(a.Mantissa, a.Exponent, precBits);

        int aTop = (int)BigInteger.Abs(a.Mantissa).GetBitLength() + a.Exponent;
        int bTop = (int)BigInteger.Abs(b.Mantissa).GetBitLength() + b.Exponent;
        if (aTop - bTop > precBits + 8) return Round(a.Mantissa, a.Exponent, precBits);
        if (bTop - aTop > precBits + 8) return Round(b.Mantissa, b.Exponent, precBits);

        if (a.Exponent >= b.Exponent)
        {
            int diff = a.Exponent - b.Exponent;
            return Round((a.Mantissa << diff) + b.Mantissa, b.Exponent, precBits);
        }
        else
        {
            int diff = b.Exponent - a.Exponent;
            return Round(a.Mantissa + (b.Mantissa << diff), a.Exponent, precBits);
        }
    }

    public static BigFloat Sub(BigFloat a, BigFloat b, int precBits) => Add(a, b.Negate(), precBits);

    public static BigFloat Mul(BigFloat a, BigFloat b, int precBits)
    {
        if (a.IsZero || b.IsZero) return Zero;
        return Round(a.Mantissa * b.Mantissa, a.Exponent + b.Exponent, precBits);
    }

    public static BigFloat Div(BigFloat a, BigFloat b, int precBits)
    {
        if (b.IsZero) throw new DivideByZeroException();
        if (a.IsZero) return Zero;
        int sign = a.Sign * b.Sign;
        BigInteger absA = BigInteger.Abs(a.Mantissa);
        BigInteger absB = BigInteger.Abs(b.Mantissa);
        int shift = precBits + (int)absB.GetBitLength() - (int)absA.GetBitLength() + 4;
        BigInteger q;
        int exp;
        if (shift >= 0)
        {
            q = (absA << shift) / absB;
            exp = a.Exponent - b.Exponent - shift;
        }
        else
        {
            q = absA / (absB << (-shift));
            exp = a.Exponent - b.Exponent - shift;
        }
        return Round(sign < 0 ? -q : q, exp, precBits);
    }

    public static BigFloat Sqrt(BigFloat a, int precBits)
    {
        if (a.Sign < 0) throw new ArgumentOutOfRangeException(nameof(a), "Sqrt of negative BigFloat.");
        if (a.IsZero) return Zero;
        // Adjust exponent to even and shift so integer sqrt has precBits+4 bits.
        int targetBits = precBits + 4;
        long curBits = a.Mantissa.GetBitLength();
        int shift = 2 * targetBits - (int)curBits;
        if (((a.Exponent - shift) & 1) != 0) shift++;
        BigInteger scaled = shift >= 0 ? (a.Mantissa << shift) : (a.Mantissa >> (-shift));
        int newExp = (a.Exponent - shift) / 2;
        BigInteger root = IntegerSqrt(scaled);
        return Round(root, newExp, precBits);
    }

    private static BigInteger IntegerSqrt(BigInteger n)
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

    public int CompareTo(BigFloat other)
    {
        if (Sign != other.Sign) return Sign.CompareTo(other.Sign);
        if (IsZero) return 0;
        if (Exponent >= other.Exponent)
        {
            int diff = Exponent - other.Exponent;
            if (diff > 4096) return Sign;
            return (Mantissa << diff).CompareTo(other.Mantissa);
        }
        else
        {
            int diff = other.Exponent - Exponent;
            if (diff > 4096) return -Sign;
            return Mantissa.CompareTo(other.Mantissa << diff);
        }
    }

    public ExactRational ToExactRational()
    {
        if (IsZero) return ExactRational.Zero;
        if (Exponent >= 0) return new ExactRational(Mantissa << Exponent, BigInteger.One);
        return new ExactRational(Mantissa, BigInteger.One << (-Exponent));
    }

    public double ToDouble()
    {
        if (IsZero) return 0.0;
        int sign = Sign;
        BigInteger abs = BigInteger.Abs(Mantissa);
        long bl = abs.GetBitLength();
        if (bl > 60)
        {
            int sh = (int)(bl - 60);
            double d = Math.ScaleB((double)(abs >> sh), Exponent + sh);
            return sign < 0 ? -d : d;
        }
        double v = Math.ScaleB((double)abs, Exponent);
        return sign < 0 ? -v : v;
    }

    public double MagnitudeUpperDouble()
    {
        double d = Math.Abs(ToDouble());
        return double.IsFinite(d) ? Math.BitIncrement(d) : d;
    }
}
