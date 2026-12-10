using System.Diagnostics;
using System.Text.Json;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Workspace;
using Animusphere.Experiments.G3;
using Microsoft.Extensions.DependencyInjection;

namespace Animusphere.Desktop.Bootstrap;

internal static class BProductionCheck
{
    internal static int Run(string output, string? expectedFailure = null)
    {
        Directory.CreateDirectory(output);
        try
        {
            using var services = DesktopCompositionRoot.BuildServiceProvider();
            var backend = services.GetRequiredService<WindowsG3Backend>();
            var boundary = services.GetRequiredService<IFsmAnalysisService>();
            var capability = boundary.GetCapabilityReport();
            Require(!capability.IsRunnable && !capability.CanBeUnlockedBySettings &&
                    !capability.CanBeUnlockedByReferenceImport && !capability.CanBeUnlockedByEnvironmentDetection,
                "analysis lock");
            foreach (var origin in Enum.GetValues<AnalysisInvocationOrigin>())
                Require(!boundary.EvaluateAdmission(origin).IsAllowed, $"analysis lock for {origin}");

            if (expectedFailure is not null)
            {
                try
                {
                    using var unexpected = backend.Open();
                    throw new InvalidOperationException("deployment opened despite the induced fault");
                }
                catch (G3DeploymentException failure) when (failure.Code == expectedFailure)
                {
                    Write(output, new { passed = true, failure.Code, failure.Message, capability });
                    return 0;
                }
            }

            using var session = backend.Open();
            var worker = session.Worker;
            var budget = session.Budget;
            var k = new double[8, 8];
            var kg = new double[8, 8];
            for (int i = 0; i < 8; i++)
            {
                k[i, i] = 4;
                kg[i, i] = 1;
                if (i > 0) k[i, i - 1] = k[i - 1, i] = 1;
            }
            var healthy = session.Certifier.Certify(k, kg, 1, budget, DataSourceKind.Synthetic);
            Require(healthy.Certification.Status == SpectrumCertificationStatus.CertifiedFullSpectrum &&
                    healthy.Certification.PublishedCount == 1 &&
                    Math.Abs(healthy.Certification.PublishedLambdas![0] -
                             (4 - 2 * Math.Cos(Math.PI / 9))) < 1e-10,
                $"guarded analytical check: {healthy.Certification.ReasonCode}");
            Require(worker.LastLaunchTimeline is { AssignedBeforeResume: true } launch &&
                    launch.KernelReadbackJobLimitBytes == budget.MaxWorkerTreePeakBytes, "Job applied before resume");
            int pid = worker.ActiveWorkerPid ?? throw new InvalidOperationException("worker PID missing");
            using var process = Process.GetProcessById(pid);
            var modules = process.Modules.Cast<ProcessModule>()
                .Where(m => m.ModuleName is "animusphere_g3_abi_v1.dll" or "VCRUNTIME140.dll" or "ucrtbase.dll" or "KERNEL32.DLL" or "coreclr.dll")
                .Select(m => new { m.ModuleName, m.FileName }).ToArray();
            Require(modules.Any(m => string.Equals(m.FileName, session.Native.ResolvedFullPath, StringComparison.OrdinalIgnoreCase)),
                "OS loaded pinned native module");
            var launchEvidence = worker.LastLaunchTimeline;
            var callEvidence = worker.LastCallTimeline;

            var guarded = session.Certifier.Certify(k, kg, 1,
                budget with { MaxExplicitFp64StageBytes = 5200 }, DataSourceKind.Synthetic);
            Require(guarded.Certification.Status == SpectrumCertificationStatus.RefusedResourceBudget &&
                    guarded.Certification.PublishedCount == 0, "explicit workspace budget");
            var startup = session.Certifier.Certify(k, kg, 1,
                budget with { MaxWorkerTreePeakBytes = 32768 }, DataSourceKind.Synthetic);
            Require(startup.Certification.Status == SpectrumCertificationStatus.RefusedResourceBudget &&
                    startup.Certification.PublishedCount == 0, "startup budget");

            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            var cancelled = session.Certifier.Certify(k, kg, 1, budget,
                DataSourceKind.Synthetic, ct: cancellation.Token);
            Require(cancelled.Certification.Status == SpectrumCertificationStatus.Cancelled &&
                    cancelled.Certification.PublishedCount == 0, "pre-cancelled request");
            var whileQuarantined = session.Certifier.Certify(k, kg, 1, budget, DataSourceKind.Synthetic);
            Require(whileQuarantined.Certification.ReasonCode == "CertificationQuarantined" &&
                    whileQuarantined.Certification.PublishedCount == 0, "cancelled session stays quarantined");
            Require(session.Certifier.TryRecover(budget), "explicit recovery after cancellation");
            var expired = session.Certifier.Certify(k, kg, 1, budget,
                DataSourceKind.Synthetic, "expired-batch", WindowsG3Backend.FrozenSource, false,
                null, null, null, DateTime.UtcNow.AddSeconds(-1));
            Require(session.Certifier.TryRecover(budget), "explicit recovery after expired deadline");
            var recovered = session.Certifier.Certify(k, kg, 1, budget, DataSourceKind.Synthetic);
            Require(recovered.Certification.Status == SpectrumCertificationStatus.CertifiedFullSpectrum &&
                    recovered.Certification.PublishedCount == 1, "healthy computation after recovery");
            Require(expired.Certification.Status == SpectrumCertificationStatus.RefusedTimeout &&
                    expired.Certification.PublishedCount == 0, "expired batch request");

            session.Dispose();
            Require(process.WaitForExit(budget.CancelGraceMs), "worker exit after session disposal");
            Write(output, new
            {
                passed = true, capability, session.Native, budget, pid, modules, launchEvidence, callEvidence,
                workerExited = process.HasExited, healthy = healthy.Certification,
                guarded = guarded.Certification, startup = startup.Certification,
                cancelled = cancelled.Certification, quarantine = whileQuarantined.Certification,
                expired = expired.Certification, recovered = recovered.Certification
            });
            return 0;
        }
        catch (Exception failure)
        {
            File.WriteAllText(Path.Combine(output, "failure.txt"), failure.ToString());
            return 1;
        }
    }

    private static void Require(bool condition, string step)
    {
        if (!condition) throw new InvalidOperationException(step);
    }

    private static void Write(string output, object evidence) =>
        File.WriteAllText(Path.Combine(output, "b-product-check.json"), JsonSerializer.Serialize(evidence, new JsonSerializerOptions
        {
            WriteIndented = true,
            NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals,
            Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
        }));
}
