using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Elements;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.MatrixAssembly;
using MathNet.Numerics.LinearAlgebra.Double;

namespace Animusphere.Cufsm.Classification;

internal static class CfsmCertifiedSelection
{
    internal static bool HasCompletePrefix(LengthAnalysisPointResult point, SolverPrecisionOptions precision)
    {
        var modes = point.Modes;
        if (point.RequestedModeCount != precision.RequestedModeCount || point.MissingRootCount != 0 ||
            modes.Count < point.RequestedModeCount || modes.Count > point.ValidPositiveRootCount) return false;

        // The pinned G3-R adapter stores its own full-spectrum and publication counts in
        // the result. Check that witness even when an entire trailing mode AND its residuals
        // were lost together during transport.
        var certificates = point.Diagnostics.Where(d => d.Code == "G3.CertifiedFullSpectrum").ToArray();
        if (certificates.Length != 1 || certificates[0].Severity != DiagnosticSeverity.Info ||
            !certificates[0].Reason.Contains(FormattableString.Invariant($" | Pos={point.ValidPositiveRootCount} Neg="), StringComparison.Ordinal) ||
            !certificates[0].Reason.EndsWith(FormattableString.Invariant($" Pub={modes.Count}"), StringComparison.Ordinal))
            return false;

        // The original certifier publishes one left and one right residual per member,
        // including members beyond the requested prefix when it ends inside a cluster.
        var left = point.Diagnostics.Where(d => d.Code == "K2.LeftResidual").ToArray();
        var right = point.Diagnostics.Where(d => d.Code == "K2.RightResidual").ToArray();
        if (left.Length != modes.Count || right.Length != modes.Count) return false;
        double tolerance = Math.Min(1e-8, precision.NormalizedResidualTolerance);
        int cluster = 1;
        for (int i = 0; i < modes.Count; i++)
        {
            var mode = modes[i];
            if (i > 0)
            {
                double gap = mode.LoadFactorLambda - modes[i - 1].LoadFactorLambda;
                if (gap < 0) return false;
                if (gap > 1e-6 * mode.LoadFactorLambda) cluster++;
            }
            string entity = (i + 1).ToString(CultureInfo.InvariantCulture);
            if (mode.ModeIndex != i + 1 || mode.ClusterId != cluster ||
                mode.LoadFactorLambda <= precision.PositiveEigenvalueFloor ||
                left[i].EntityId != entity || right[i].EntityId != entity ||
                left[i].NumericValue is not double l || right[i].NumericValue is not double r ||
                !(l >= 0 && r >= 0 && Math.Max(l,r) == mode.NormalizedResidual && mode.NormalizedResidual <= tolerance))
                return false;
        }
        return modes[^1].ClusterId == modes[point.RequestedModeCount - 1].ClusterId;
    }

    internal static bool HasRunIdentity(AnalysisResult result)
    {
        string? id = result.Manifest.EvidenceId;
        if (result.SignatureScan is { } trace)
        {
            // Adaptive runs have their own ID. The per-point solves each use a distinct worker ID.
            return id is { Length: 42 } && id.StartsWith("g3r-sweep-", StringComparison.Ordinal) &&
                Guid.TryParseExact(id.AsSpan(10), "N", out _) &&
                trace.LongWavelength is { Branches.Count: > 0 } tracking &&
                tracking.Branches.All(b => b.EvidenceReference == $"{id}/{b.TrackId}");
        }
        // The fixed scan manifest retains the final worker envelope, even when an earlier point is selected.
        if (result.Points.Count == 0 || id == null || !IsWorkerId(id)) return false;
        var receipts = result.Points[^1].Diagnostics.Where(d => d.Code == "K2.MatrixIdentity").ToArray();
        return receipts.Length == 1 && receipts[0].Reason.EndsWith(" run=" + id, StringComparison.Ordinal);
    }

    private static bool IsWorkerId(string id) =>
        id.Length == 16 && id.StartsWith("g3r-", StringComparison.Ordinal) && id.AsSpan(4).IndexOfAnyExcept("0123456789abcdef") < 0;

    internal static bool HasMatrixIdentity(LengthAnalysisPointResult point, AssembledSystemMatrices system)
    {
        var identities = point.Diagnostics.Where(d => d.Code == "K2.MatrixIdentity").ToArray();
        if (identities.Length != 1) return false;
        var reduced = system.ReducedSystem;
        string prefix = $"K={Hash(reduced.ReducedElasticStiffness)} Kg={Hash(reduced.ReducedGeometricStiffness)} run=";
        return identities[0].Reason.StartsWith(prefix, StringComparison.Ordinal) && IsWorkerId(identities[0].Reason[prefix.Length..]);
    }

    private static string Hash(DenseMatrixBuffer matrix)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] column = new byte[matrix.RowCount * sizeof(double)];
        for (int j = 0; j < matrix.ColumnCount; j++)
        {
            for (int i = 0; i < matrix.RowCount; i++)
                BinaryPrimitives.WriteDoubleLittleEndian(column.AsSpan(i * sizeof(double)), matrix[i, j]);
            hash.AppendData(column);
        }
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    internal static double CheckEigenpairs(AssembledSystemMatrices system, BucklingMode[] modes,
        SolverPrecisionOptions precision, CancellationToken token)
    {
        var k = DenseMatrix.OfArray(system.GlobalElasticStiffness.ToArray2D());
        var g = DenseMatrix.OfArray(system.GlobalGeometricStiffness.ToArray2D());
        double kNorm = k.FrobeniusNorm(), gNorm = g.FrobeniusNorm(), maximum = 0;
        foreach (var mode in modes)
        {
            token.ThrowIfCancellationRequested();
            if (!mode.DofMap.ExternalNodeIds.SequenceEqual(system.DofMap.ExternalNodeIds) ||
                !mode.DofMap.LongitudinalTerms.SequenceEqual(system.DofMap.LongitudinalTerms))
                throw new InvalidDataException("The selected displacement DOF order differs from the certified matrix order.");
            var v = DenseVector.OfArray(mode.RawEigenvector.ToArray());
            var u = v / v.AbsoluteMaximum();
            double lambda = mode.LoadFactorLambda;
            double error = (k * u - lambda * (g * u)).L2Norm() / ((kNorm + lambda * gNorm) * u.L2Norm());
            if (!(error <= Math.Min(1e-8, precision.NormalizedResidualTolerance)))
                throw new InvalidDataException("The selected raw displacement fails its original matrix equation.");
            maximum = Math.Max(maximum, error);
        }
        return maximum;
    }
}
