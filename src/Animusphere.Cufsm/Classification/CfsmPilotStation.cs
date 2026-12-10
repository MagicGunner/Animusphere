using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Animusphere.Cufsm.Contracts;

namespace Animusphere.Cufsm.Classification;

// The shipped reference packet supplies bases and independent eigenspaces at exact verified stations.
internal sealed record CfsmPilotStation(string Id, double Length, double[][] Xy, double[] Stress,
    int[] Ranks, double[][] Basis, double[][] Elastic, double[][] Geometric, double[] Roots,
    double[][] Vectors, double[][] Percent, int[] Members, double[] ClusterPercent)
{
    private static readonly (string Id, string Hash)[] Files =
    [
        ("axial-intermediate", "02f297a015955ec969ea0d2f7145478dd5900ee3de3f4b3f90c6cc0b0603baf0"),
        ("axial-short", "eba75aef5ad52a437408bf155ffa4f6c547bfa54500b048f1c3845d4dd52b98e"),
        ("axial-long", "c54043c3e39e23d14fc031179d4ec5c93a4b29dbb8f6328544df77d70a6797c6"),
        ("bending", "6753d5bc139a4062fa9455a8aa71d7bd592fd5d5548866cf4388053aef513f73"),
        ("mesh-variant", "85abd396cb1b4ef2c4fc6ec99e171119c66af45b0118588ddfd41b14bafe0aee"),
        ("axial-cluster", "1c81f48918b4ef2eb35ee0e2406f0255b4ff6ba8eb749c54b92343313634e028")
    ];

    internal static CfsmPilotStation[] Load(string directory)
    {
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        return Files.Select(file =>
        {
            string json = File.ReadAllText(Path.Combine(directory, file.Id + ".json")).TrimEnd('\r', '\n');
            if (Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(json))) != file.Hash)
                throw new InvalidDataException("CUFSM reference packet digest mismatch: " + file.Id);
            return JsonSerializer.Deserialize<CfsmPilotStation>(json, options)!;
        }).ToArray();
    }

    internal bool Matches(SectionMesh mesh, ReferenceStressResult stress)
    {
        if (mesh.TopologyKind != SectionTopologyKind.Open || mesh.Nodes.Count != Xy.Length ||
            mesh.Strips.Count != Xy.Length - 1 || stress.NodalStresses.Count != Xy.Length)
            return false;
        for (int i = 0; i < Xy.Length; i++)
        {
            var node = mesh.Nodes[i];
            var load = stress.NodalStresses[i];
            if (node.Id != i + 1 || node.DofFlags != NodeDofFlags.AllFree ||
                Math.Abs(node.XMm - Xy[i][0]) > 1e-10 || Math.Abs(node.ZMm - Xy[i][1]) > 1e-10 ||
                load.NodeId != node.Id || !(Math.Abs(load.LongitudinalStressMpa - Stress[i]) <= 1e-10))
                return false;
        }
        return mesh.Strips.Select((s, i) => s.StartNodeId == i + 1 && s.EndNodeId == i + 2 &&
            s.ThicknessMm == 0.8 && s.RegionKind != SectionRegionKind.Corner).All(x => x);
    }

    internal int[] Cluster(int mode)
    {
        int first = mode - 1, last = first;
        while (first > 0 && Near(first - 1)) first--;
        while (last + 1 < Roots.Length && Near(last)) last++;
        return Enumerable.Range(first + 1, last - first + 1).ToArray();

        bool Near(int i) => Roots[i + 1] - Roots[i] <= 1e-6 * Roots[i + 1];
    }
}
