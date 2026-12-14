using System.Numerics;

namespace Animusphere.Experiments.G3;

// Independent inertia check at zero for symmetric, ill-conditioned G.
// Intervals represent multiples of 2^-240. Products and quotients in
// each Schur update cancel that scale. No floating point pivot decisions.
internal static class IntervalInertia
{
    private readonly record struct Range(BigInteger Lo, BigInteger Hi)
    {
        public BigInteger Magnitude => BigInteger.Max(BigInteger.Abs(Lo), BigInteger.Abs(Hi));
        public static Range operator +(Range a, Range b) => new(a.Lo + b.Lo, a.Hi + b.Hi);
        public static Range operator -(Range a, Range b) => new(a.Lo - b.Hi, a.Hi - b.Lo);

        public static Range Update(Range a, Range b, Range pivot)
        {
            BigInteger x = a.Lo * b.Lo, y = a.Lo * b.Hi, z = a.Hi * b.Lo, w = a.Hi * b.Hi;
            var lo = BigInteger.Min(BigInteger.Min(x,y),BigInteger.Min(z,w));
            var hi = BigInteger.Max(BigInteger.Max(x,y),BigInteger.Max(z,w));
            x = lo / pivot.Lo;
            y = lo / pivot.Hi;
            z = hi / pivot.Lo;
            w = hi / pivot.Hi;
            return new(BigInteger.Min(BigInteger.Min(x,y),BigInteger.Min(z,w)) - 1,
                BigInteger.Max(BigInteger.Max(x,y),BigInteger.Max(z,w)) + 1);
        }
    }

    internal static (bool, int, int, double, string) Check(double[,] g, DateTime deadline, CancellationToken ct, int nullityLowerBound = 0)
    {
        int n = g.GetLength(0);
        var failed = (false, 0, 0, double.PositiveInfinity, "IntervalPivotUnverified");
        var a = new Range[n,n];
        var active = Enumerable.Range(0,n).ToList();
        for (int i = 0; i < n; i++)
            for (int j = i; j < n; j++)
            {
                if (g[i,j] != g[j,i]) return failed;
                double v = Math.ScaleB(g[i,j], 240);
                if (!double.IsFinite(v) || Math.Abs(v) >= Math.ScaleB(1,287)) return failed;
                a[i,j] = a[j,i] = new(new BigInteger(Math.Floor(v)), new BigInteger(Math.Ceiling(v)));
            }
        int neg = 0;
        // Each pivot proves one dimension of rank by congruence. Once
        // n - bound pivots are certified, the remaining Schur complement
        // has rank zero by the independently verified kernel lower bound.
        if (nullityLowerBound < 0 || nullityLowerBound > n) return failed;
        while (active.Count > nullityLowerBound)
        {
            if (ct.IsCancellationRequested || DateTime.UtcNow > deadline) return failed;
            int p = active[0], q = p;
            foreach (int i in active)
                if (a[i,i].Magnitude > a[p,p].Magnitude) p = i;
            BigInteger largest = 2 * a[p,p].Magnitude;
            bool shear = false;
            foreach (int i in active)
                foreach (int j in active)
                    if (i < j && a[i,j].Magnitude > largest)
                    {
                        largest = a[i,j].Magnitude;
                        p = i;
                        q = j;
                        shear = true;
                    }
            if (largest.GetBitLength() > 288) return failed;
            if (shear)
            {
                // Congruence e_p <- e_p + e_q gives a nonzero pivot even
                // when both diagonal entries vanish.
                a[p,p] = a[p,p] + a[q,q] + a[p,q] + a[p,q];
                foreach (int i in active)
                    if (i != p) a[i,p] = a[p,i] = a[i,p] + a[i,q];
            }
            var pivot = a[p,p];
            if (pivot.Lo <= 0 && pivot.Hi >= 0) return failed;
            if (pivot.Hi < 0) neg++;
            active.Remove(p);
            int[] adjacent = active.Where(i => a[i,p] != default).ToArray();
            foreach (int i in adjacent)
                foreach (int j in adjacent)
                    if (j >= i)
                        a[i,j] = a[j,i] = a[i,j] - Range.Update(a[i,p], a[j,p], pivot);
        }
        // The exact Schur complements are enclosed throughout, no
        // approximate congruence or residual correction is used.
        return (true, neg, n - neg - nullityLowerBound, 0, nullityLowerBound == 0 ? "IntervalLDL240" : "IntervalLDL240+Reflection");
    }
}
