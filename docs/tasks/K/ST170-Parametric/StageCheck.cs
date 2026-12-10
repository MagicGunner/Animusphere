using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Experiments.G3;

namespace Animusphere.Desktop.Bootstrap;

internal static class St170ParametricStageCheck
{
    // Replay the two stages on saved original buffers to retain both envelopes and their own budgets.
    public static void Run(string folder, string input)
    {
        var options = new JsonSerializerOptions { NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals };
        foreach (string file in Directory.EnumerateFiles(input, "fixed*.json").Order())
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            var point = doc.RootElement;
            double[] Read(string key) => point.GetProperty(key).Deserialize<double[]>()!;
            int n = point.GetProperty("order").GetInt32();
            var k=Read("K"); var f=Read("F"); var g=Read("G");
            using var session=new WindowsG3Backend().Open();
            var solver=new G3GeneralizedEigenSolverAdapter(session.Certifier,session.Budget);
            var timer=Stopwatch.StartNew();
            solver.Solve(new(n,k,f,MatrixStorageOrder.ColumnMajor,new(requestedModeCount:1)));
            var preload=solver.LastEnvelope!;
            double preloadMs=timer.Elapsed.TotalMilliseconds;
            bool stable=preload.Certification.Status is SpectrumCertificationStatus.CertifiedFullSpectrum or SpectrumCertificationStatus.InsufficientPositiveRoots &&
                preload.Certification.Components.Where(c=>c.Kind=="pos").All(c=>c.LambdaLo>1);
            if (!stable || point.GetProperty("status").GetString()!="CertifiedModes")
                throw new InvalidDataException("Expected certified stable sample "+file);
            var shiftedK=k.Zip(f,(a,b)=>a-b).ToArray();
            timer.Restart();
            solver.Solve(new(n,shiftedK,g,MatrixStorageOrder.ColumnMajor,new()));
            var shifted=solver.LastEnvelope!;
            double shiftedMs=timer.Elapsed.TotalMilliseconds;
            if (shifted.Certification.ReasonCode!=point.GetProperty("env").GetProperty("Certification").GetProperty("ReasonCode").GetString())
                throw new InvalidDataException("Shifted replay differs "+file);
            File.WriteAllText(Path.Combine(folder,Path.GetFileName(file)),JsonSerializer.Serialize(new {
                source=file,preload,preloadMs,preloadLeft=preload.Certification.PublishedLeftVectorsColMajor,
                shifted,shiftedMs,shiftedLeft=shifted.Certification.PublishedLeftVectorsColMajor },options));
        }
    }
}
