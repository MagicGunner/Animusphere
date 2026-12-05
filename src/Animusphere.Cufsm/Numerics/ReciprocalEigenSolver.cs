using System.Numerics;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using MathNet.Numerics.Providers.LinearAlgebra;
using static Animusphere.Cufsm.Contracts.EigenCandidateDisposition;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Animusphere.Cufsm.Tests")]

namespace Animusphere.Cufsm.Numerics;

/// <summary>
/// Dense trial backend G1 for K phi = lambda Kg phi in consistently scaled reduced DOFs.
/// Lambda and residual are dimensionless. Returns unit Euclidean vectors in input order.
/// See docs/tasks/G for cutoffs and limitations.
/// </summary>
internal sealed class ReciprocalEigenSolver : IGeneralizedEigenSolver
{
    private const double Roundoff = 2.2204460492503131e-16;
    private const double ClusterGap = 1e-6;

    public string BackendName => "Math.NET managed reciprocal";
    public string BackendVersion => $"G1/{typeof(ManagedLinearAlgebraProvider).Assembly.GetName().Version}";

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
            if (!double.IsFinite(k.Scale) || !double.IsFinite(g.Scale))
                return Fail("NonFiniteInput", "K or Kg contains a non-finite entry.");

            var h = k.SymmetricCopy(out kDeviation);
            var b = g.SymmetricCopy(out gDeviation);
            double deviation = Math.Max(kDeviation, gDeviation);
            if (deviation > Math.Min(options.SymmetryTolerance, 64 * Roundoff))
                return Fail("AsymmetricInput", "K or Kg exceeds the roundoff symmetry limit.");
            if (deviation > 0)
                Note("Symmetrized", "Averaged transposed entries in working storage.", deviation, DiagnosticSeverity.Warning);

            var provider = new ManagedLinearAlgebraProvider();
            try
            {
                provider.CholeskyFactor(h, n);
            }
            catch (ArgumentException)
            {
                return Fail("NonPositiveK", "Cholesky failed. Check mechanisms, constraints and DOF scales.");
            }

            definite = true;
            double pivot = Enumerable.Range(0, n).Min(i => h[i * n + i]);
            if (!double.IsFinite(pivot) || pivot * pivot <= 1e-12)
                return Fail("SmallPivot", "Scaled K has an unsafe Cholesky pivot. Check conditioning and DOF scales.");

            // H X = Kg / scaleG, then B H^T = X. No inverse is formed.
            for (int i = 0; i < n; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Forward(h, b, n, i * n, 1);
            }
            for (int i = 0; i < n; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Forward(h, b, n, i, n);
            }

            double bMax = b.Max(Math.Abs);
            if (b.Any(x => !double.IsFinite(x)))
                return Fail("TransformOverflow", "Non-finite triangular solve.");
            double skew = 0;
            for (int i = 0; i < n; i++)
                for (int j = 0; j < i; j++)
                {
                    int a = i * n + j, c = j * n + i;
                    skew = Math.Max(skew, Math.Abs(b[a] - b[c]));
                    b[a] = b[c] = 0.5 * b[a] + 0.5 * b[c];
                }
            if (skew > 64 * n * Roundoff * bMax)
                return Fail("TransformSkew", "Triangular solve lost symmetry.");
            if (skew > 0)
                Note("TransformAveraged", "Relative skew before averaging B.", skew / bMax, DiagnosticSeverity.Info);

            var z = new double[b.Length];
            var spectrum = new Complex[n];
            cancellationToken.ThrowIfCancellationRequested();
            provider.EigenDecomp(true, n, b, z, spectrum, new double[b.Length]);
            double ratio = k.Scale / g.Scale;
            if (!double.IsNormal(ratio) || spectrum.Any(x => !double.IsFinite(x.Real) || x.Imaginary != 0))
                return Fail("InvalidSpectrum", "Unsafe scale ratio or invalid symmetric eigendecomposition.");

            double cutoff = 64 * n * Roundoff * spectrum.Max(x => Math.Abs(x.Real));
            for (int index = 0; index < n; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                double mu = spectrum[index].Real;
                double lambda = mu == 0 ? double.PositiveInfinity : ratio / mu;
                if (Math.Abs(mu) <= cutoff)
                {
                    Note("UnresolvedReciprocal", $"Candidate {index}: zero or unresolved scaled reciprocal.", mu,
                        DiagnosticSeverity.Warning);
                    all.Add(new(lambda, 0, mu == 0 ? RejectedNonFinite : RejectedZeroOrNearZero, null, null, null));
                    continue;
                }
                if (!double.IsNormal(lambda))
                {
                    Note("UnsafeRoot", $"Candidate {index}: load factor outside normal range.");
                    all.Add(new(lambda, 0, RejectedNonFinite, null, null, null));
                    continue;
                }

                var phi = Recover(h, z, n, index);
                double residual = Residual(k, g, phi, lambda / ratio);
                if (!double.IsFinite(residual) || residual > options.NormalizedResidualTolerance)
                {
                    Note("ResidualFailure", $"Candidate {index}: invalid vector or excessive original-pencil residual.");
                    all.Add(new(lambda, 0, RejectedResidualTooHigh,
                        double.IsFinite(residual) ? residual : null, null, null));
                    continue;
                }
                var disposition = lambda < 0 ? RejectedNegative :
                    lambda <= options.PositiveEigenvalueFloor ? RejectedZeroOrNearZero : AcceptedPositiveReal;
                all.Add(new(lambda, 0, disposition, residual, null, phi));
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

    private static double[] Recover(double[] h, double[] z, int n, int column)
    {
        var phi = new double[n];
        double normSquared = 0;
        for (int i = n - 1; i >= 0; i--)
        {
            double sum = z[column * n + i];
            for (int j = i + 1; j < n; j++)
                sum -= h[i * n + j] * phi[j];
            phi[i] = sum / h[i * n + i];
            normSquared += phi[i] * phi[i];
        }
        double norm = Math.Sqrt(normSquared);
        for (int i = 0; i < n; i++)
            phi[i] /= norm;
        return phi;
    }

    // Original (unaveraged) pencil. Common division by scaleK cancels from the quotient.
    private static double Residual(ScaledInput k, ScaledInput g, double[] phi, double scaledLambda)
    {
        double squared = 0, vectorSquared = 0;
        for (int i = 0; i < phi.Length; i++)
        {
            double r = k.DotRow(i, phi) - scaledLambda * g.DotRow(i, phi);
            squared += r * r;
            vectorSquared += phi[i] * phi[i];
        }
        double denominator = (k.Norm + Math.Abs(scaledLambda) * g.Norm) * Math.Sqrt(vectorSquared);
        return denominator > 0 && double.IsFinite(denominator) ? Math.Sqrt(squared) / denominator : double.NaN;
    }

    private sealed class ScaledInput
    {
        private readonly ReadOnlyMemory<double> data;
        private readonly int n;
        private readonly bool rowMajor;
        public double Scale { get; }
        public double Norm { get; }

        public ScaledInput(ReadOnlyMemory<double> data, GeneralizedEigenProblem problem)
        {
            this.data = data;
            n = problem.Dimension;
            rowMajor = problem.StorageOrder == MatrixStorageOrder.RowMajor;
            double max = 0;
            foreach (double x in data.Span)
                max = Math.Max(max, Math.Abs(x));
            Scale = max == 0 ? 1 : max;
            double squared = 0;
            foreach (double x in data.Span)
            {
                double scaled = x / Scale;
                squared += scaled * scaled;
            }
            Norm = Math.Sqrt(squared);
        }

        public double[] SymmetricCopy(out double deviation)
        {
            var buffer = new double[data.Length];
            var original = data.Span;
            deviation = 0;
            for (int i = 0; i < n; i++)
                for (int j = 0; j <= i; j++)
                {
                    int a = i * n + j, b = j * n + i;
                    double x = original[a] / Scale, y = original[b] / Scale;
                    deviation = Math.Max(deviation, Math.Abs(x - y));
                    buffer[a] = buffer[b] = (x + y) * 0.5;
                }
            return buffer;
        }

        public double DotRow(int row, double[] vector)
        {
            var original = data.Span;
            int start = rowMajor ? row * n : row;
            int stride = rowMajor ? 1 : n;
            double sum = 0;
            for (int j = 0; j < n; j++)
                sum += original[start + j * stride] / Scale * vector[j];
            return sum;
        }
    }
}
