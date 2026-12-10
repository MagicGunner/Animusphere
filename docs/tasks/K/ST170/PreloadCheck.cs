using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Experiments.G3;

namespace Animusphere.Desktop.Bootstrap;

internal static class St170PreloadCheck
{
    public static int ReplayPrefixes(string folder,string input,string historical)
    {
        using var session=new WindowsG3Backend().Open();
        var solver=new G3GeneralizedEigenSolverAdapter(session.Certifier,session.Budget);
        foreach (string file in Directory.EnumerateFiles(historical,"*-i*.json").Order())
        {
            string id=Path.GetFileName(file);
            if (!(id.StartsWith("axial-") || id.StartsWith("mx-") && id.Contains("-s1-"))) continue;
            using var old=JsonDocument.Parse(File.ReadAllText(file));
            if (id.StartsWith("axial-") && old.RootElement.GetProperty("status").GetString()!="Uncertified") continue;
            using var current=JsonDocument.Parse(File.ReadAllText(Path.Combine(input,id)));
            var point=current.RootElement;
            int n=point.GetProperty("order").GetInt32();
            double[] k=point.GetProperty("K").Deserialize<double[]>()!,g=point.GetProperty("G").Deserialize<double[]>()!;
            solver.Solve(new(n,k,g,MatrixStorageOrder.ColumnMajor,new()));
            var cert=solver.LastEnvelope!.Certification;
            if (cert.PublishedLeftVectorsColMajor is null || cert.PublishedCount!=point.GetProperty("modes").GetArrayLength())
                throw new InvalidDataException("Prefix replay incomplete: "+id);
            File.WriteAllText(Path.Combine(folder,id),JsonSerializer.Serialize(new { solver.LastEnvelope,
                left=cert.PublishedLeftVectorsColMajor,right=cert.PublishedVectorsColMajor },
                new JsonSerializerOptions { NumberHandling=JsonNumberHandling.AllowNamedFloatingPointLiterals }));
        }
        return 0;
    }

    // Independent replay of each stage on saved FP64 buffers, including refused preloads.
    public static int Run(string folder, string input)
    {
        var options = new JsonSerializerOptions { NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals };
        foreach (var file in Directory.EnumerateFiles(input, "fixed*-t*-s1-i*.json").Order())
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            var point = document.RootElement;
            double[] Read(string key) => point.GetProperty(key).Deserialize<double[]>()!;
            var k = Read("K");
            var f = Read("F");
            var g = Read("G");
            int n = point.GetProperty("order").GetInt32();
            using var session = new WindowsG3Backend().Open();
            var solver = new G3GeneralizedEigenSolverAdapter(session.Certifier, session.Budget);
            var timer = Stopwatch.StartNew();
            solver.Solve(new(n,k,f,MatrixStorageOrder.ColumnMajor,new(requestedModeCount:1)));
            var preload = solver.LastEnvelope!;
            var preloadMs = timer.Elapsed.TotalMilliseconds;
            var shiftedK = k.Zip(f,(elastic,initial) => elastic-initial).ToArray();
            var status = point.GetProperty("status").GetString()!;
            bool entered = !status.StartsWith("Initial", StringComparison.Ordinal);
            G3CertificationEnvelope? shifted = null;
            double? shiftedMs = null;
            if (entered)
            {
                timer.Restart();
                solver.Solve(new(n,shiftedK,g,MatrixStorageOrder.ColumnMajor,new()));
                shifted = solver.LastEnvelope;
                shiftedMs = timer.Elapsed.TotalMilliseconds;
            }
            var last = shifted ?? preload;
            if (last.Certification.ReasonCode != point.GetProperty("env").GetProperty("Certification").GetProperty("ReasonCode").GetString())
                throw new InvalidDataException("Replay disagrees with original stage decision: " + file);
            File.WriteAllText(Path.Combine(folder, Path.GetFileName(file)), JsonSerializer.Serialize(new
                { source = file, status, preload, preloadMs, preloadLeft=preload.Certification.PublishedLeftVectorsColMajor,
                  shiftedK, shifted, shiftedMs, shiftedLeft=shifted?.Certification.PublishedLeftVectorsColMajor }, options));
        }
        return 0;
    }
}