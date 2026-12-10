using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;

namespace Animusphere.Desktop.Editor;

/// <summary>
/// Computes a deterministic SHA-256 fingerprint over a frozen canonical <see cref="AnalysisInput"/>.
/// Because all values are converted to canonical units (mm, N, MPa, N*mm) before hashing,
/// switching UI display units without changing physical values preserves the same fingerprint.
/// </summary>
public static class EditorInputFingerprint
{
    public static string Compute(
        string caseId,
        CaseOriginKind caseOrigin,
        MaterialDefinition material,
        SectionMesh mesh,
        LoadingDefinition loading,
        AnalysisType analysisType,
        SignatureSweepSpecification? signatureSweep,
        MemberAnalysisSpecification? memberAnalysis,
        SolverPrecisionOptions precision,
        string source,
        double? fixedAxialForceN = null)
    {
        ArgumentNullException.ThrowIfNull(material);
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(loading);
        ArgumentNullException.ThrowIfNull(precision);

        var sb = new StringBuilder(512);
        sb.Append("animusphere-analysis-input-v1\n");
        sb.Append(ContractMetadata.ContractSchemaVersion).Append('|')
          .Append(caseId).Append('|')
          .Append((int)caseOrigin).Append('|')
          .Append(source).Append('\n');

        sb.Append("MAT:")
          .Append(material.Id).Append('|')
          .Append(material.Name).Append('|')
          .Append((int)material.Model).Append('|')
          .Append(DoubleBitsHex(material.ExMpa)).Append('|')
          .Append(DoubleBitsHex(material.EyMpa)).Append('|')
          .Append(DoubleBitsHex(material.NuX)).Append('|')
          .Append(DoubleBitsHex(material.NuY)).Append('|')
          .Append(DoubleBitsHex(material.ShearModulusMpa)).Append('|')
          .Append((int)material.UnitSystem).Append('\n');

        sb.Append("MESH:")
          .Append(mesh.SectionId).Append('|')
          .Append(mesh.ContentHash ?? string.Empty).Append('|')
          .Append(mesh.Nodes.Count.ToString(CultureInfo.InvariantCulture)).Append('|')
          .Append(mesh.Strips.Count.ToString(CultureInfo.InvariantCulture)).Append('\n');

        sb.Append("LOAD:")
          .Append(loading.Id).Append('|')
          .Append((int)loading.InputKind).Append('|');
        if (loading.CentroidalLoading is { } c)
        {
            sb.Append((int)c.AxisConvention).Append('|')
              .Append(DoubleBitsHex(c.AxialForceN)).Append('|')
              .Append(DoubleBitsHex(c.MomentXMxNmm)).Append('|')
              .Append(DoubleBitsHex(c.MomentZMzNmm));
        }
        else if (loading.NodalStresses is { } stresses)
        {
            sb.Append(stresses.Count.ToString(CultureInfo.InvariantCulture));
            foreach (NodalStressEntry entry in stresses.OrderBy(e => e.NodeId))
            {
                sb.Append(';').Append(entry.NodeId.ToString(CultureInfo.InvariantCulture))
                  .Append('=').Append(DoubleBitsHex(entry.LongitudinalStressMpa));
            }
        }

        if (fixedAxialForceN is double preload)
        {
            sb.Append("|FIXED-N:").Append(DoubleBitsHex(preload));
        }

        sb.Append('\n');

        sb.Append("ANALYSIS:").Append((int)analysisType).Append('|');
        if (analysisType == AnalysisType.SignatureCurve && signatureSweep is not null)
        {
            sb.Append("SIG:").Append((int)signatureSweep.LengthKind).Append('|')
              .Append((int)signatureSweep.EndCondition).Append('|')
              .Append(signatureSweep.HalfWavelengthsMm.Count.ToString(CultureInfo.InvariantCulture));
            foreach (double a in signatureSweep.HalfWavelengthsMm)
            {
                sb.Append(',').Append(DoubleBitsHex(a));
            }
        }
        else if (analysisType == AnalysisType.GeneralBoundaryMember && memberAnalysis is not null)
        {
            sb.Append("MEM:").Append((int)memberAnalysis.LengthKind).Append('|')
              .Append(DoubleBitsHex(memberAnalysis.MemberLengthMm)).Append('|')
              .Append((int)memberAnalysis.EndCondition).Append('|')
              .Append(string.Join(",", memberAnalysis.LongitudinalTerms));
        }

        sb.Append('\n');

        sb.Append("PREC:")
          .Append(precision.RequestedModeCount.ToString(CultureInfo.InvariantCulture)).Append('|')
          .Append(precision.IncludeClusterCompletion ? '1' : '0').Append('|')
          .Append(DoubleBitsHex(precision.NormalizedResidualTolerance)).Append('|')
          .Append(DoubleBitsHex(precision.SymmetryTolerance)).Append('|')
          .Append(DoubleBitsHex(precision.PositiveEigenvalueFloor)).Append('|')
          .Append(precision.ToleranceVersion).Append('\n');

        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()));
        return Convert.ToHexStringLower(hash);
    }

    private static string DoubleBitsHex(double value)
    {
        double normalized = value == 0.0 ? 0.0 : value;
        return BitConverter.DoubleToInt64Bits(normalized).ToString("X16", CultureInfo.InvariantCulture);
    }
}
