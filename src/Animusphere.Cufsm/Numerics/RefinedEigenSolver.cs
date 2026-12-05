using System.Numerics;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using MathNet.Numerics.Providers.LinearAlgebra;
using static Animusphere.Cufsm.Contracts.EigenCandidateDisposition;

namespace Animusphere.Cufsm.Numerics;

/// <summary>
/// Dense trial backend G-R for K phi = lambda Kg phi in consistently scaled reduced DOFs.
/// Lambda and residual are dimensionless. Returns unit Euclidean vectors in input order.
/// See docs/tasks/G for cutoffs and limitations.
/// </summary>
internal sealed class RefinedEigenSolver : IGeneralizedEigenSolver
{
    private const double Roundoff = 2.2204460492503131e-16;
    private const double ClusterGap = 1e-6;

    public string BackendName => "Math.NET managed refined reciprocal";
    public string BackendVersion => $"GR1/{typeof(ManagedLinearAlgebraProvider).Assembly.GetName().Version}";

    public GeneralizedEigenSolveResult Solve(GeneralizedEigenProblem problem, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(problem);
        int n = problem.Dimension;
        var options = problem.Precision;
        var notes = new List<Diagnostic>();
        var all = new List<GeneralizedEigenCandidate>();
        var selected = new List<GeneralizedEigenCandidate>();
        double kDeviation = 0, gDeviation = 0;
        bool definite = false;

        void Note(string code, string reason, double? value = null, DiagnosticSeverity level = DiagnosticSeverity.Error)
            => notes.Add(new(code, level, AnalysisStage.EigenSolve, reason, NumericValue: value));

        GeneralizedEigenSolveResult Result(ExecutionStatus status) =>
            new(BackendName, BackendVersion, status, definite, kDeviation, gDeviation,
                selected.AsReadOnly(), all.AsReadOnly(), Math.Max(0, options.RequestedModeCount - selected.Count),
                notes.AsReadOnly());

        GeneralizedEigenSolveResult Fail(string code, string reason)
        {
            Note(code, reason);
            return Result(ExecutionStatus.Failed);
        }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var k = new ScaledInput(problem.ElasticStiffnessMatrix, problem);
            var g = new ScaledInput(problem.GeometricStiffnessMatrix, problem);
            if (!k.Finite || !g.Finite)
                return Fail("NonFiniteInput", "K or Kg contains a non-finite entry.");

            if (!k.Lossless || !g.Lossless)
                return Fail("ScaleLoss", "Binary normalization lost input precision.");

            var elastic = k.SymmetricCopy(out kDeviation);
            var geometric = g.SymmetricCopy(out gDeviation);
            double deviation = Math.Max(kDeviation, gDeviation);
            if (deviation > Math.Min(options.SymmetryTolerance, 64 * Roundoff))
                return Fail("AsymmetricInput", "K or Kg exceeds the roundoff symmetry limit.");
            if (deviation > 0)
                Note("Symmetrized", "Averaged transposed entries in working storage.", deviation, DiagnosticSeverity.Warning);

            var provider = new ManagedLinearAlgebraProvider();
            // D is a common binary DOF scaling. Test the original K as well, so
            // equilibration cannot hide an unsafe pivot or a near mechanism.
            var d = new double[n];
            double upper = 0, lower = double.PositiveInfinity;
            for (int i = 0; i < n; i++)
            {
                double diag = elastic[i * n + i], off = 0;
                if (diag <= 0)
                    return Fail("NonPositiveK", "Nonpositive elastic diagonal.");
                d[i] = Math.ScaleB(1, Math.Min(20, -Math.ILogB(diag) / 2));
                for (int j = 0; j < n; j++)
                    if (i != j) off += Math.Abs(elastic[i * n + j]);
                upper = Math.Max(upper, diag + off);
                lower = Math.Min(lower, diag - off);
            }
            var h = Balance(elastic, d);
            if (!Factor(h, n, provider))
                return Fail("NonPositiveK", "Cholesky failed. Check mechanisms and constraints.");
            definite = true;
            double pivot = Enumerable.Range(0, n).Min(i => h[i * n + i] / d[i]);
            if (!double.IsFinite(pivot) || pivot * pivot <= 1e-12 * k.Max)
                return Fail("SmallPivot", "Unsafe original elastic pivot.");
            // Gershgorin or shifted Cholesky tests lambda_min(K) > 1e-12 ||K||_inf.
            if (lower <= 1e-12 * upper)
            {
                var shifted = (double[])elastic.Clone();
                for (int i = 0; i < n; i++) shifted[i * n + i] -= 1e-12 * upper;
                if (!Factor(shifted, n, provider))
                    return Fail("IllConditionedK", "Elastic spectral lower bound not established.");
            }

            bool diagonal = IsDiagonal(elastic, n) && IsDiagonal(geometric, n);
            var z = new double[h.Length];
            var mu = new double[n];
            if (diagonal)
            {
                // Decoupled DOFs have exact homogeneous pairs (Kii, Gii).
                // Avoid square roots and reciprocal rounding at the load floor.
                for (int i = 0; i < n; i++)
                {
                    z[i * n + i] = 1;
                    mu[i] = geometric[i * n + i] / elastic[i * n + i];
                }
            }
            else
            {
                var b = Balance(geometric, d);
                if (!Whiten(h, b, n, cancellationToken, out var skew))
                    return Fail("TransformSkew", "Non-finite or asymmetric transformed pencil.");
                if (skew > 0)
                    Note("TransformAveraged", "Relative skew before averaging B.", skew, DiagnosticSeverity.Info);
                var spectrum = new Complex[n];
                cancellationToken.ThrowIfCancellationRequested();
                provider.EigenDecomp(true, n, b, z, spectrum, new double[b.Length]);
                if (spectrum.Any(x => !double.IsFinite(x.Real) || x.Imaginary != 0))
                    return Fail("InvalidSpectrum", "Invalid symmetric eigendecomposition.");

                mu = spectrum.Select(x => x.Real).ToArray();
                BackTransform(h, z, n, cancellationToken);
                for (int j = 0; j < z.Length; j++) z[j] *= d[j % n];
            }

            double cutoff = 64 * n * Roundoff * mu.Max(Math.Abs);
            // A near mechanism enlarges K-normalized vectors. The geometric
            // Rayleigh quotient can then lose its sign even above the EVD cutoff.
            bool UncertainSign()
            {
                if (mu.Min(Math.Abs) <= cutoff) return true;
                if (diagonal) return false;
                for (int j = 0; j < n; j++)
                {
                    double norm2 = 0;
                    for (int i = 0; i < n; i++) norm2 += z[j * n + i] * z[j * n + i];
                    if (Math.Abs(mu[j]) <= 64 * n * Roundoff * g.Norm * norm2) return true;
                }
                return false;
            }
            bool ambiguous = UncertainSign();
            // Reproject the entire basis when a normwise EVD error could be
            // magnified by the spectral spread. Keep the small directions first.
            if (!diagonal && g.Max > 0 && (ambiguous || mu.Min(Math.Abs) <= 1e-6 * mu.Max(Math.Abs)))
            {
                if (!Refine(elastic, geometric, mu, z, provider, cancellationToken))
                    return Fail("RefinementFailure", "Full-basis Rayleigh-Ritz correction failed.");
                Note("RefinedSpectrum", "Reprojected the original symmetric pencil.", null, DiagnosticSeverity.Info);
                cutoff = 64 * n * Roundoff * mu.Max(Math.Abs);
                ambiguous |= UncertainSign();
            }

            if (ambiguous)
            {
                Note("UnresolvedReciprocal", "Normwise separation insufficient. Checking rank and finite intervals.",
                    cutoff, DiagnosticSeverity.Warning);
                if (g.Max == 0)
                    Array.Clear(mu);
                else if (deviation != 0 || (!diagonal && !ExactInertia.Resolve(elastic, geometric, mu, cutoff, cancellationToken)))
                    return Fail("UncertifiedSpectrum", "Cannot establish nullity and finite spectrum of supplied pencil.");
                Note("VerifiedNullity", "Nullity of supplied binary Kg. Upstream rounding may have changed rank.",
                    diagonal ? Enumerable.Range(0, n).Count(i => geometric[i * n + i] == 0) : mu.Count(x => x == 0), DiagnosticSeverity.Info);
            }

            for (int index = 0; index < n; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var phi = z.AsSpan(index * n, n).ToArray();
                double norm = Math.Sqrt(phi.Sum(x => x * x));
                if (!double.IsNormal(norm))
                    return Fail("InvalidVector", "Non-finite or zero basis vector.");
                for (int i = 0; i < n; i++) phi[i] /= norm;

                int ii = index * n + index;
                bool infinite = diagonal ? geometric[ii] == 0 : mu[index] == 0;
                int exponent = infinite || diagonal ? 0 : Math.ILogB(mu[index]);
                double lambda = infinite ? double.PositiveInfinity : diagonal ?
                    problem.ElasticStiffnessMatrix.Span[ii] / problem.GeometricStiffnessMatrix.Span[ii] :
                    Math.ScaleB(1 / Math.ScaleB(mu[index], -exponent), k.Exponent - g.Exponent - exponent);
                if (!infinite && !double.IsNormal(lambda))
                    return Fail("UnsafeRoot", "Finite load factor outside normal range.");

                if (!diagonal && lambda > 0 && !infinite &&
                    Math.Abs(lambda - options.PositiveEigenvalueFloor) <=
                        (ambiguous ? 1e-8 : 64 * n * Roundoff) * lambda)
                    return Fail("UncertainFloor", "Cannot reliably classify a root at the load-factor floor.");

                // Form homogeneous weights from the returned lambda (including its rounding).
                double residual = Residual(k, g, phi, lambda);
                if (infinite && g.Max == 0)
                    all.Add(new(lambda, 0, RejectedNonFinite, null, null, phi));
                else if (!double.IsFinite(residual) || residual > options.NormalizedResidualTolerance)
                {
                    Note("ResidualFailure", $"Candidate {index}: excessive original-pencil residual.");
                    all.Add(new(lambda, 0, RejectedResidualTooHigh, double.IsFinite(residual) ? residual : null, null, phi));
                }
                else
                {
                    var kind = infinite ? RejectedNonFinite : lambda < 0 ? RejectedNegative :
                        lambda <= options.PositiveEigenvalueFloor ? RejectedZeroOrNearZero : AcceptedPositiveReal;
                    all.Add(new(lambda, 0, kind, residual, null, phi));
                }
            }

            // A failed lower root must never be replaced by a higher passing root.
            if (notes.Any(d => d.Severity == DiagnosticSeverity.Error))
                return Result(ExecutionStatus.Failed);

            var ordered = Enumerable.Range(0, n)
                .Where(i => all[i].Disposition == AcceptedPositiveReal)
                .OrderBy(i => all[i].RealPart);
            int cluster = 0;
            double previous = 0;
            foreach (int i in ordered)
            {
                double value = all[i].RealPart;
                if (value - previous > ClusterGap * value)
                    cluster++;
                previous = value;
                all[i] = all[i] with { ClusterId = cluster };
                if (selected.Count < options.RequestedModeCount ||
                    (options.IncludeClusterCompletion && selected[^1].ClusterId == cluster))
                    selected.Add(all[i]);
            }
            cancellationToken.ThrowIfCancellationRequested();
            if (selected.Count == 0)
                return Fail("NoPositiveRoot", "No resolved positive root above the load-factor floor.");
            if (selected.Count < options.RequestedModeCount)
                return Fail("InsufficientRoots", "Full spectrum exhausted before the requested count.");
            return Result(ExecutionStatus.Completed);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            all.Clear();
            selected.Clear();
            return Result(ExecutionStatus.Cancelled);
        }
        catch (MathNet.Numerics.NonConvergenceException)
        {
            return Fail("NonConvergence", "Symmetric eigendecomposition did not converge.");
        }
    }

    private static bool IsDiagonal(double[] a, int n)
    {
        for (int i = 0; i < n; i++)
            for (int j = 0; j < i; j++)
                if (a[i * n + j] != 0) return false;
        return true;
    }

    private static double[] Balance(double[] a, double[] d)
    {
        int n = d.Length;
        var balanced = new double[a.Length];
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
                balanced[j * n + i] = d[j] * a[j * n + i] * d[i];
        return balanced;
    }

    private static bool Factor(double[] a, int n, ManagedLinearAlgebraProvider provider)
    {
        try
        {
            provider.CholeskyFactor(a, n);
            return a.All(double.IsFinite);
        }
        catch (ArgumentException) { return false; }
    }

    // H X = G, B H^T = X. All work matrices use column-major storage.
    private static bool Whiten(double[] h, double[] b, int n, CancellationToken token, out double skew)
    {
        for (int i = 0; i < n; i++)
        {
            token.ThrowIfCancellationRequested();
            Forward(h, b, n, i * n, 1);
        }
        for (int i = 0; i < n; i++)
        {
            token.ThrowIfCancellationRequested();
            Forward(h, b, n, i, n);
        }
        skew = 0;
        double max = b.Max(Math.Abs);
        for (int i = 0; i < n; i++)
            for (int j = 0; j < i; j++)
            {
                int p = i * n + j, q = j * n + i;
                skew = Math.Max(skew, Math.Abs(b[p] - b[q]));
                b[p] = b[q] = (b[p] + b[q]) * 0.5;
            }
        if (max > 0) skew /= max;
        return b.All(double.IsFinite) && skew <= 64 * n * Roundoff;
    }

    private static void Forward(double[] h, double[] x, int n, int start, int stride)
    {
        for (int i = 0; i < n; i++)
        {
            double sum = x[start + i * stride];
            for (int j = 0; j < i; j++)
                sum -= h[j * n + i] * x[start + j * stride];
            x[start + i * stride] = sum / h[i * n + i];
        }
    }

    private static void BackTransform(double[] h, double[] z, int n, CancellationToken token)
    {
        for (int c = 0; c < n; c++)
        {
            token.ThrowIfCancellationRequested();
            for (int i = n - 1; i >= 0; i--)
            {
                double sum = z[c * n + i];
                for (int j = i + 1; j < n; j++)
                    sum -= h[i * n + j] * z[c * n + j];
                z[c * n + i] = sum / h[i * n + i];
            }
        }
    }

    // Re-evaluate small directions before larger ones in the triangular
    // reduction. This keeps contamination by the large diagonal out of the
    // leading small block. No single-vector inverse iteration at multiple roots.
    private static bool Refine(double[] k, double[] g, double[] mu, double[] z,
        ManagedLinearAlgebraProvider provider, CancellationToken token)
    {
        int n = mu.Length;
        var order = Enumerable.Range(0, n).OrderBy(i => Math.Abs(mu[i])).ToArray();
        var x = new double[z.Length];
        for (int j = 0; j < n; j++)
            Array.Copy(z, n * order[j], x, n * j, n);
        var h = Project(k, x, n, token);
        var b = Project(g, x, n, token);
        if (!Factor(h, n, provider) || !Whiten(h, b, n, token, out _))
            return false;
        var v = new double[b.Length];
        if (!Jacobi(b, v, mu, token)) return false;
        BackTransform(h, v, n, token);
        for (int j = 0; j < n; j++)
        {
            token.ThrowIfCancellationRequested();
            for (int i = 0; i < n; i++)
                z[j * n + i] = Dot(x, i, n, v, j * n, n);
        }
        return true;
    }

    // X^T A X. Compute the triangle using A times the smaller-|mu|
    // direction for each pair to limit cancellation for geometric stiffness.
    private static double[] Project(double[] a, double[] x, int n, CancellationToken token)
    {
        var result = new double[a.Length];
        var ax = new double[n];
        for (int j = 0; j < n; j++)
        {
            token.ThrowIfCancellationRequested();
            for (int i = 0; i < n; i++)
                ax[i] = Dot(a, i * n, 1, x, j * n, n);
            for (int i = j; i < n; i++)
                result[i * n + j] = result[j * n + i] = Dot(ax, 0, 1, x, i * n, n);
        }
        return result;
    }

    // Compensate both multiplication (FMA) and addition (TwoSum).
    private static double Dot(double[] a, int start, int stride, double[] x, int offset, int n)
    {
        double sum = 0, correction = 0;
        for (int j = 0; j < n; j++)
        {
            double u = a[start + j * stride], w = x[offset + j];
            double p = u * w, next = sum + p, t = next - sum;
            correction += ((sum - (next - t)) + (p - t)) + Math.FusedMultiplyAdd(u, w, -p);
            sum = next;
        }
        return sum + correction;
    }

    // Cyclic symmetric Jacobi on an almost diagonal pencil. Local relative
    // stopping avoids a second absolute spectral deflation of small blocks.
    private static bool Jacobi(double[] a, double[] v, double[] mu, CancellationToken token)
    {
        int n = mu.Length;
        for (int i = 0; i < n; i++) v[i * n + i] = 1;
        for (int sweep = 0; sweep < 32; sweep++)
        {
            bool done = true;
            for (int p = 0; p < n; p++)
            {
                token.ThrowIfCancellationRequested();
                for (int q = p + 1; q < n; q++)
                {
                    int pp = p * n + p, qq = q * n + q;
                    double off = a[p * n + q];
                    if (Math.Abs(off) <= Roundoff * Math.Sqrt(Math.Abs(a[pp])) * Math.Sqrt(Math.Abs(a[qq])))
                        continue;
                    done = false;
                    double diff = (a[qq] - a[pp]) * 0.5;
                    double t = off / (diff + Math.CopySign(double.Hypot(diff, off), diff));
                    double c = 1 / Math.Sqrt(1 + t * t), s = c * t;
                    a[pp] -= t * off;
                    a[qq] += t * off;
                    a[p * n + q] = a[q * n + p] = 0;
                    for (int i = 0; i < n; i++)
                    {
                        int l = p * n + i, r = q * n + i;
                        (v[l], v[r]) = (c * v[l] - s * v[r], s * v[l] + c * v[r]);
                        if (i == p || i == q) continue;
                        (a[l], a[r]) = (c * a[l] - s * a[r], s * a[l] + c * a[r]);
                        a[i * n + p] = a[l];
                        a[i * n + q] = a[r];
                    }
                }
            }
            if (!done) continue;
            for (int i = 0; i < n; i++) mu[i] = a[i * n + i];
            return mu.All(double.IsFinite);
        }
        return false;
    }

    private static double Residual(ScaledInput k, ScaledInput g, double[] phi, double lambda)
    {
        double a = 1, b = 0;
        if (double.IsFinite(lambda))
        {
            int exp = Math.ILogB(lambda);
            int delta = exp + g.Exponent - k.Exponent;
            a = Math.ScaleB(Math.ScaleB(lambda, -exp), Math.Min(0, delta));
            b = Math.ScaleB(1, -Math.Max(0, delta));
        }
        double squared = 0, vectorSquared = 0;
        for (int i = 0; i < phi.Length; i++)
        {
            double r = b * k.DotRow(i, phi) - a * g.DotRow(i, phi);
            squared += r * r;
            vectorSquared += phi[i] * phi[i];
        }
        double denom = (b * k.Norm + Math.Abs(a) * g.Norm) * Math.Sqrt(vectorSquared);
        return denom > 0 ? Math.Sqrt(squared) / denom : double.NaN;
    }

    // Lossless binary scaling, original rows contiguous for full-spectrum checks.
    private sealed class ScaledInput
    {
        private readonly double[] rows;
        private readonly int n;
        public int Exponent { get; }
        public double Max { get; }
        public double Norm { get; }
        public bool Finite { get; } = true;
        public bool Lossless { get; } = true;

        public ScaledInput(ReadOnlyMemory<double> data, GeneralizedEigenProblem problem)
        {
            n = problem.Dimension;
            rows = new double[data.Length];
            double max = 0;
            foreach (double x in data.Span)
            {
                if (!double.IsFinite(x)) { Finite = false; return; }
                max = Math.Max(max, Math.Abs(x));
            }
            Exponent = max == 0 ? 0 : Math.ILogB(max);
            Max = Math.ScaleB(max, -Exponent);
            double squared = 0;
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++)
                {
                    double x = data.Span[problem.StorageOrder == MatrixStorageOrder.RowMajor ? i * n + j : j * n + i];
                    double y = rows[i * n + j] = Math.ScaleB(x, -Exponent);
                    if (Math.ScaleB(y, Exponent) != x) Lossless = false;
                    squared += y * y;
                }
            Norm = Math.Sqrt(squared);
        }

        public double[] SymmetricCopy(out double deviation)
        {
            // Both the unaveraged rows and this symmetric view are read-only thereafter.
            var copy = rows;
            deviation = 0;
            for (int i = 0; i < n; i++)
                for (int j = 0; j < i; j++)
                {
                    int a = i * n + j, b = j * n + i;
                    if (rows[a] == rows[b]) continue;
                    if (ReferenceEquals(copy, rows)) copy = (double[])rows.Clone();
                    deviation = Math.Max(deviation, Math.Abs(rows[a] - rows[b]));
                    copy[a] = copy[b] = (rows[a] + rows[b]) * 0.5;
                }
            if (deviation > 0) deviation = Math.Max(double.Epsilon, deviation / Max);
            return copy;
        }

        public double DotRow(int row, double[] vector)
        {
            double sum = 0;
            for (int j = 0; j < n; j++) sum += rows[row * n + j] * vector[j];
            return sum;
        }
    }
}
