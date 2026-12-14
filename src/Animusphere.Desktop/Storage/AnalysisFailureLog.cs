using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Elements;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.MatrixAssembly;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.Storage;

/// <summary>Retain immutable reduced buffers for non-certified points and the last
/// completed point. Format and write only after releasing the solver slot and timer.</summary>
internal sealed class AnalysisFailureLog(AnalysisInput input, ProjectStorageOptions storage)
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly long _start = Stopwatch.GetTimestamp();
    private readonly List<Point> _failed = [];
    private readonly List<double> _completed = [];
    private Point? _active;
    private Point? _last;
    internal int DeadlineMs { get; set; }

    internal Point Begin(double lengthMm) => _active = new Point(lengthMm);

    internal void Complete(LengthAnalysisPointResult result)
    {
        var point = _active!;
        _completed.Add(result.LengthMm);
        point.Outcome = result.BucklingStatus?.ToString() ?? "Unknown";
        if (result.BucklingStatus != FsmBucklingPointStatus.CertifiedModes)
        {
            point.Diagnostics = result.Diagnostics;
            _failed.Add(point);
        }
        _last = point;
        _active = null;
    }

    internal AnalysisExecutionResponse Finish(AnalysisExecutionResponse response, CancellationToken caller)
    {
        if (caller.IsCancellationRequested || (response.IsSuccess && _failed.Count == 0))
            return response;

        if (_active is not null)
        {
            _active.Outcome = response.Diagnostics.FirstOrDefault()?.Code ?? response.ExecutionStatus.ToString();
            _failed.Add(_active);
        }
        // A deadline between points has no failing pencil. Label the last completed
        // one as context only, never as a failed or interrupted sample.
        if (_failed.Count == 0 && _last is not null)
        {
            _last.Outcome = "LastCertifiedContextOnly";
            _failed.Add(_last);
        }

        Diagnostic receipt;
        try
        {
            string file = Save(response);
            receipt = Diagnostic.Create("K2.FailureLog", DiagnosticSeverity.Info, AnalysisStage.Storage,
                $"Local diagnostic archive: {file}", input.CaseId);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            receipt = Diagnostic.Create("K2.FailureLogUnavailable", DiagnosticSeverity.Warning, AnalysisStage.Storage,
                $"Could not save local diagnostic archive ({error.GetType().Name}).", input.CaseId);
        }
        return response with { Diagnostics = [.. response.Diagnostics, receipt] };
    }

    private string Save(AnalysisExecutionResponse response)
    {
        double elapsedMs = Stopwatch.GetElapsedTime(_start).TotalMilliseconds;
        var utc = DateTimeOffset.UtcNow;
        string name = FormattableString.Invariant($"fsm-{utc:yyyyMMdd-HHmmssfff}Z-{Guid.NewGuid():N}.zip");
        string path = Path.Combine(storage.AnalysisLogDirectory, name);
        string temp = path + ".tmp";
        Directory.CreateDirectory(storage.AnalysisLogDirectory);
        var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (stream)
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                WriteJson(archive, "run.json", new
                {
                    Format = "Animusphere.FsmFailure/1", Utc = utc, ElapsedMs = elapsedMs, DeadlineMs,
                    Build = typeof(AnalysisFailureLog).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
                    RuntimeInformation.OSDescription, RuntimeInformation.ProcessArchitecture,
                    input.AnalysisType, input.InputHash, MeshHash = input.Mesh.ContentHash,
                    response.ExecutionStatus, response.Diagnostics, response.CapabilitySnapshot,
                    CompletedLengthsMm = _completed,
                    Points = _failed.Select((p, index) => new { Folder = Folder(index), p.LengthMm, p.Outcome, p.Phase, p.HasMatrices })
                });
                WriteJson(archive, "input.json", ProjectPackageMapper.ToDto(input));
                for (int i = 0; i < _failed.Count; i++)
                    _failed[i].Write(archive, Folder(i));
            }
            File.Move(temp, path);
            return name;
        }
        catch
        {
            File.Delete(temp);
            throw;
        }
    }

    private static string Folder(int index) => FormattableString.Invariant($"point-{index + 1:D3}/");

    private static void WriteJson<T>(ZipArchive archive, string name, T value)
    {
        using var stream = archive.CreateEntry(name, CompressionLevel.Fastest).Open();
        JsonSerializer.Serialize(stream, value, Json);
    }

    internal sealed class Point(double lengthMm)
    {
        private DenseMatrixBuffer? _k, _kg, _kgFixed, _effective;
        private DofReductionMap? _map;
        private string? _method;
        internal bool HasMatrices => _k is not null;
        internal double LengthMm => lengthMm;
        internal string Outcome { get; set; } = "Interrupted";
        internal string Phase { get; private set; } = "Assembly";
        internal IReadOnlyList<Diagnostic> Diagnostics { get; set; } = [];

        internal void Assembled(AssembledSystemMatrices? system)
        {
            if (system is null) return;
            _method = system.MethodVersion;
            _map = system.ReducedSystem.ReductionMap;
            _k = system.ReducedSystem.ReducedElasticStiffness;
            _kg = system.ReducedSystem.ReducedGeometricStiffness;
            Phase = "ReducedSystem";
        }

        internal void Preload(AssembledSystemMatrices? preload)
        {
            _kgFixed = preload?.ReducedSystem.ReducedGeometricStiffness;
            Phase = _kgFixed is null ? "PreloadAssembly" : "Preload";
        }

        internal void Variable(DenseMatrixBuffer stiffness)
        {
            if (_kgFixed is not null) _effective = stiffness;
            Phase = "Variable";
        }

        internal void Write(ZipArchive archive, string folder)
        {
            var matrices = new Dictionary<string, MatrixSymmetryMetrics>();
            Add("K", _k);
            Add("Kg", _kg);
            Add("KgFixed", _kgFixed);
            Add("Keff", _effective);
            WriteJson(archive, folder + "point.json", new
            {
                LengthMm, Outcome, Phase, Diagnostics, Method = _method, Order = _k?.RowCount,
                ReducedDofsZeroBased = _map?.FreeToFullDofIndices.Select(_map.DofMap.Resolve),
                Matrices = matrices
            });

            void Add(string key, DenseMatrixBuffer? matrix)
            {
                if (matrix is null) return;
                using var writer = new StreamWriter(archive.CreateEntry(folder + key + ".csv", CompressionLevel.Fastest).Open());
                for (int row = 0; row < matrix.RowCount; row++)
                {
                    for (int col = 0; col < matrix.ColumnCount; col++)
                    {
                        if (col > 0) writer.Write(',');
                        writer.Write(matrix[row, col].ToString("R", CultureInfo.InvariantCulture));
                    }
                    writer.WriteLine();
                }
                matrices.Add(key, matrix.ComputeSymmetryMetrics());
            }
        }
    }
}
