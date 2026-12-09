using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Experiments.G3;

namespace Animusphere.Desktop.Bootstrap;

internal static class St170PreloadCheck
{
    // Independent replay of each stage on saved FP64 buffers, including refused preloads.
    public static int Run(string folder, string input)
    {
        var options = new JsonSerializerOptions { NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals };
        foreach (var file in Directory.EnumerateFiles(input, "fixed*-t4-s1-i*.json").Order())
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
                { source = file, status, preload, preloadMs, shiftedK, shifted, shiftedMs }, options));
        }
        return 0;
    }
}