using System.Numerics;

namespace Animusphere.Cufsm.Numerics;

/// <summary>
/// GR1 diagnostic for symmetric binary64 pencils with positive definite K.
/// Inertia of G - t K counts scaled reciprocals below/equal to t.
/// Only used when normwise separation from zero is insufficient.
/// </summary>
internal static class ExactInertia
{
    // Limit integer growth and cubic work per bracket. Larger unresolved
    // pencils require an independent backend, never a silent truncation.
    internal const int MaxOrder = 16;

    internal static bool Resolve(double[] k, double[] g, double[] mu, double cutoff, CancellationToken token)
    {
        int n = mu.Length;
        if (n > MaxOrder) return false;
        var order = Enumerable.Range(0, n).OrderBy(i => mu[i]).ToArray();
        var (negative, zero) = Count(k, g, n, 0, token);
        for (int rank = 0; rank < n; rank++)
        {
            int j = order[rank];
            if (rank >= negative && rank < negative + zero)
            {
                if (Math.Abs(mu[j]) > cutoff) return false;
                mu[j] = 0;
                continue;
            }
            if (!double.IsNormal(mu[j]) || (mu[j] < 0) != (rank < negative)) return false;
            // Check every ordered finite root, including multiplicities. An
            // interval about the numerical estimate must contain that rank.
            double radius = 1e-8 * Math.Abs(mu[j]);
            var lo = Count(k, g, n, mu[j] - radius, token);
            var hi = Count(k, g, n, mu[j] + radius, token);
            if (lo.Negative > rank || hi.Negative + hi.Zero <= rank) return false;
        }
        return true;
    }

    // Exact integer significand and power of two, including subnormals.
    private static (BigInteger M, int E) Binary(double x)
    {
        if (x == 0) return (BigInteger.Zero, 0);
        int e = Math.ILogB(x) - 52;
        long m = (long)Math.ScaleB(x, -e);
        int trailing = BitOperations.TrailingZeroCount((ulong)Math.Abs(m));
        return (m >> trailing, e + trailing);
    }

    private static (int Negative, int Zero) Count(double[] k, double[] g, int n, double t, CancellationToken token)
    {
        var (m, e) = Binary(t);
        int shift = Math.Min(g.Min(x => Binary(x).E), k.Min(x => Binary(x).E) + e);
        var a = new BigInteger[n, n];
        for (int i = 0; i < n; i++)
            for (int j = 0; j <= i; j++)
            {
                var (u, s) = Binary(g[i * n + j]);
                var (v, r) = Binary(k[i * n + j]);
                a[i, j] = a[j, i] = (u << (s - shift)) - ((m * v) << (e + r - shift));
            }

        // Symmetric fraction-free elimination (Bareiss). The actual LDL^T
        // pivot is the ratio of successive leading nonzero minors.
        int negative = 0, zero = 0;
        var previous = BigInteger.One;
        for (int p = 0; p < n; p++)
        {
            token.ThrowIfCancellationRequested();
            if (a[p, p].IsZero)
            {
                int q = p + 1;
                while (q < n && a[p, q].IsZero) q++;
                if (q == n) { zero++; continue; }
                // Congruence e_p -> e_p +/- e_q gives a nonzero pivot.
                int sign = (2 * a[p, q] + a[q, q]).IsZero ? -1 : 1;
                a[p, p] = 2 * sign * a[p, q] + a[q, q];
                for (int j = p + 1; j < n; j++)
                    a[p, j] = a[j, p] = a[p, j] + sign * a[q, j];
            }
            var pivot = a[p, p];
            if (pivot.Sign != previous.Sign) negative++;
            for (int i = p + 1; i < n; i++)
                for (int j = p + 1; j <= i; j++)
                    a[i, j] = a[j, i] = (pivot * a[i, j] - a[i, p] * a[j, p]) / previous;
            previous = pivot;
        }
        return (negative, zero);
    }
}
