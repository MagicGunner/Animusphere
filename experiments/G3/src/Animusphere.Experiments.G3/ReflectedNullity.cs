namespace Animusphere.Experiments.G3;

// A candidate permutation reverses pairs within each half of the DOF list.
// The ordering only suggests a witness. Check every entry (including zeros)
// before using it. No tolerance, section metadata or loading sign is used.
internal static class ReflectedNullity
{
    internal static int LowerBound(double[,] g)
    {
        int n = g.GetLength(0);
        if (n % 4 != 0 || n == 0 || g.GetLength(1) != n) return 0;
        int half = n / 2;
        int Reverse(int i)
        {
            int pair = i % half / 2;
            int opposite = half / 2 - 1 - pair;
            return i / half * half + 2 * opposite + i % 2;
        }
        var indices = Enumerable.Range(0, n).Select(Reverse).ToArray();
        var seen = new bool[n];
        int lower = 0;
        var queue = new Queue<int>();
        for (int start = 0; start < n; start++)
        {
            if (seen[start]) continue;
            seen[start] = true;
            queue.Enqueue(start);
            var members = new HashSet<int>();
            while (queue.TryDequeue(out int i))
            {
                members.Add(i);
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
            // On an invariant odd component S'GS = -G and det(S)^2 = 1
            // imply det(G) = -det(G). Distinct components give independent
            // kernel vectors. The disk count must still prove equality.
            if (members.Count % 2 == 1 && members.All(i => members.Contains(indices[i]))) lower++;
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
