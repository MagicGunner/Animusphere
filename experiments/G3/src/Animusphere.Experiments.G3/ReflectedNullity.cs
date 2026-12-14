namespace Animusphere.Experiments.G3;

// Search the cyclic reflections of the paired DOFs. A candidate ordering
// is only a witness: every entry, including every zero, must agree exactly.
internal static class ReflectedNullity
{
    internal static int LowerBound(double[,] g)
    {
        int n = g.GetLength(0);
        if (n % 4 != 0 || n == 0 || g.GetLength(1) != n) return 0;
        int nodes = n / 4;
        int best = 0;
        for (int offset = nodes - 1; offset >= 0; offset--)
        {
            // The usual open ordering is tested first. Closed paths can
            // start at any corner, so the mirror index is not fixed.
            if (g[0,0] != -g[2*offset,2*offset]) continue;
            int Reverse(int i)
            {
                int node = (i / 2) % nodes;
                int opposite = (offset - node + nodes) % nodes;
                return i / (2 * nodes) * (2 * nodes) + 2 * opposite + i % 2;
            }
            int[] indices = Enumerable.Range(0, n).Select(Reverse).ToArray();
            best = Math.Max(best, Check(g, indices));
        }
        return best;
    }

    private static int Check(double[,] g, int[] indices)
    {
        int n = indices.Length;
        int half = n / 2;
        var seen = new bool[n];
        int lower = 0;
        var queue = new Queue<int>();
        for (int start = 0; start < n; start++)
        {
            if (seen[start]) continue;
            seen[start] = true;
            queue.Enqueue(start);
            int trace = 0;
            while (queue.TryDequeue(out int i))
            {
                if (indices[i] == i) trace += i < half ? 1 : -1;
                for (int j = 0; j < n; ++j)
                {
                    // Signs of a reflection in the paired coordinate basis.
                    int signI = i < half ? 1 : -1;
                    int signJ = j < half ? 1 : -1;
                    if (g[indices[i],indices[j]] != -signI * signJ * g[i,j]) return 0;
                    if (seen[j] || (g[i,j] == 0 && g[j,i] == 0)) continue;
                    seen[j] = true;
                    queue.Enqueue(j);
                }
            }
            // A connected component containing a fixed index is invariant.
            // The signed involution S maps the + and - eigenspaces into
            // one another under G (SG = -GS). Their dimension difference
            // |tr S| is therefore a lower bound for nullity on this block.
            lower += Math.Abs(trace);
        }
        return lower;
    }

    internal static bool Matches(DenseVerificationMath.GershgorinResult proof, double[] roots, int bound)
    {
        // An isolated group of exactly 'bound' zero disks proves algebraic
        // multiplicity equals the geometric lower bound, excluding chains.
        var zero = proof.Components.Where(c => c.Kind == "inf").SelectMany(c => c.BlockCols!).ToArray();
        return zero.Length == bound && roots.Count(double.IsInfinity) == bound &&
            zero.All(i => double.IsPositiveInfinity(roots[i]));
    }
}
