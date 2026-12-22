using Avalonia;
using Microsoft.Extensions.DependencyInjection;

namespace Animusphere.Desktop.Bootstrap;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args is ["--worker", "--native-path", var nativePath])
            return WindowsG3Backend.RunWorker(nativePath);
        if (args is ["--verify-b-production", var evidence])
            return BProductionCheck.Run(evidence);
        if (args is ["--verify-b-deployment-refusal", var refusalEvidence, var expectedRefusal])
            return BProductionCheck.Run(refusalEvidence, expectedRefusal);

        if (args.Contains("--smoke-test", StringComparer.OrdinalIgnoreCase))
        {
            return RunStartupSmokeTest();
        }

        if (args is ["--verify-k2-cfsm-basis", var cfsmReference, var basisEvidence])
            return K2R33ProductCheck.Run(basisEvidence, cfsmReference);
        if (args is ["--verify-k2-r33-product", var cfsmEvidence])
            return K2R33ProductCheck.Run(cfsmEvidence);
        if (args is ["--verify-k2-r32-product", var qualificationEvidence])
            return K2R32ProductCheck.Run(qualificationEvidence);
        if (args is ["--verify-k2-r31", var reliabilityEvidence])
            return K2R31ReliabilityCheck.Run(reliabilityEvidence);
        if (args is ["--verify-k2-r3-adaptive", var adaptiveEvidence])
            return K2R3AdaptiveCheck.Run(adaptiveEvidence);
        if (args is ["--verify-k2-r3-signature", var signatureReference, var signatureEvidence])
            return K2R3SignatureCheck.Run(signatureReference, signatureEvidence);
        if (args is ["--verify-v101-examples", var examples, var exampleEvidence])
            return K2R3IntegrationCheck.Run(exampleEvidence, examples);
        if (args is ["--verify-k2-r3-integration", var r3Evidence])
            return K2R3IntegrationCheck.Run(r3Evidence);
        if (args is ["--verify-k2-r2-core", var r2Evidence])
            return K2CoreCheck.Run(r2Evidence, parameterized: true);
        if (args is ["--verify-k2-core", var k2Evidence])
            return K2CoreCheck.Run(k2Evidence);
        if (args is ["--verify-k1-core", var k1Evidence])
            return K1CoreCheck.Run(k1Evidence);
        if (args is ["--verify-st170-bending", var project, var suite, var bendingEvidence])
            return ProductCheck.Run(bendingEvidence, project, suite);
        if (args is ["--verify-channel-bending", var channelFile, "channel" or "channel-loads", var channelEvidence])
            return ProductCheck.Run(channelEvidence, channelFile, args[2]);
        if (args is ["--verify-saved-scan", var scanProject, var scanDirectory])
            return ProductCheck.Run(scanDirectory, scanProject, "saved");
        if (args is ["--verify-octagons", var octagons])
            return ProductCheck.Run(octagons, suite: "octagons");
        if (args is ["--verify-product", var target])
            return ProductCheck.Run(target);
        if (args is ["--verify-ui-redesign", var uiOut, var uiExamples])
            return UiRedesignCheck.Run(uiOut, uiExamples);
        if (args is ["--verify-p1-probe", var p1Out, var p1Examples])
            return UiRedesignBehaviorCheck.RunP1BaselineProbe(p1Out, p1Examples);
        if (args is ["--verify-ui-behavior", var behOut, var behExamples])
            return UiRedesignBehaviorCheck.RunFullBehaviorSuite(behOut, behExamples);
        if (args is ["--verify-ui-toolbar-child", var tbPrefs, var tbOut])
            return UiRedesignBehaviorCheck.RunToolbarChildProcessVerify(tbPrefs, tbOut);
        if (args is ["--verify-shell", var output])
            return ShellCheck.Run(output);

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        return 0;
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();

    private static int RunStartupSmokeTest()
    {
        using ServiceProvider services = DesktopCompositionRoot.BuildServiceProvider();
        MainWindowViewModel viewModel = services.GetRequiredService<MainWindowViewModel>();
        _ = BuildAvaloniaApp();

        Console.WriteLine($"Animusphere.Desktop smoke-test OK | Schema={viewModel.ContractSchemaVersion} | Upstream={viewModel.PinnedUpstreamCommit}");
        return 0;
    }
}
