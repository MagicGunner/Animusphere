using System.Globalization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Curves;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Localization;
using Animusphere.Desktop.Shell;
using Animusphere.Desktop.Shell.Hosting;
using Animusphere.Desktop.Shell.Settings;
using Animusphere.Desktop.Workspace;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Animusphere.Desktop.AlphaUi.Tests;

public sealed class EditorBilingualAndProtectionTests
{
    private static ServiceProvider BuildDesktopServices(bool syntheticDevMode = false)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IShellSettingsStore>(new JsonShellSettingsStore(
            Path.Combine(Path.GetTempPath(), $"animusphere-alphaui-test-{Guid.NewGuid():N}.json")));
        services.AddSingleton<IDirtyProjectPrompt, CancelDefaultDirtyProjectPrompt>();
        services.AddDesktopEditor();
        services.AddDesktopLocalization();
        services.AddDesktopShell();
        if (syntheticDevMode)
        {
            services.AddSingleton(sp => new ActiveProjectWorkspace(
                sp.GetRequiredService<DesktopEditorViewModel>(),
                sp.GetRequiredService<IFsmAnalysisService>(),
                sp.GetRequiredService<IProjectStoragePort>(),
                sp.GetRequiredService<IReferenceDataPort>(),
                sp.GetRequiredService<IDirtyProjectPrompt>(),
                syntheticDevelopmentMode: true));
            services.AddSingleton<IActiveProjectWorkspace>(sp => sp.GetRequiredService<ActiveProjectWorkspace>());
            services.AddSingleton<IWorkspaceResultAccessor>(sp => sp.GetRequiredService<ActiveProjectWorkspace>());
        }
        services.AddDesktopCurves();
        return services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });
    }

    [Fact]
    public void Catalogs_EditorAndCurves_PassAuditCleanlyAndRoundTripAllKeys()
    {
        using ServiceProvider sp = BuildDesktopServices();
        ILocalizationService i18n = sp.GetRequiredService<ILocalizationService>();

        LocalizationAudit audit = i18n.Audit();
        Assert.True(audit.IsClean, audit.ToString());
        Assert.Empty(audit.Issues);

        string[] allKeys = EditorCatalog.AllKeys.Concat(CurveCatalog.AllKeys).ToArray();
        Assert.NotEmpty(allKeys);

        i18n.SetLanguage(AppLanguage.ZhCn);
        var zhSnapshot = allKeys.ToDictionary(k => k, k => i18n.Lookup(k));
        Assert.All(zhSnapshot.Values, lookup =>
        {
            Assert.Equal(LookupSource.Exact, lookup.Source);
            Assert.False(string.IsNullOrWhiteSpace(lookup.Text));
        });

        i18n.SetLanguage(AppLanguage.En);
        var enSnapshot = allKeys.ToDictionary(k => k, k => i18n.Lookup(k));
        Assert.All(enSnapshot.Values, lookup =>
        {
            Assert.Equal(LookupSource.Exact, lookup.Source);
            Assert.False(string.IsNullOrWhiteSpace(lookup.Text));
        });

        i18n.SetLanguage(AppLanguage.ZhCn);
        foreach (string key in allKeys)
        {
            Assert.Equal(zhSnapshot[key].Text, i18n.Get(key));
        }

        Assert.Empty(i18n.ObservedMissingKeys);
        Assert.Empty(i18n.ObservedFallbackKeys);
    }

    [Fact]
    public void DiContainer_RegistersBothEditorAndCurvesSlotsAsAvailable()
    {
        using ServiceProvider sp = BuildDesktopServices();
        IShellModuleHostRegistry registry = sp.GetRequiredService<IShellModuleHostRegistry>();

        ShellModuleSlotDescriptor editorSlot = registry.GetSlotDescriptor(ShellModuleSlot.Editor);
        ShellModuleSlotDescriptor curvesSlot = registry.GetSlotDescriptor(ShellModuleSlot.BucklingCurve);
        ShellModuleSlotDescriptor diagSlot = registry.GetSlotDescriptor(ShellModuleSlot.AnalysisDiagnostics);

        Assert.Equal(ModuleAvailabilityState.Available, editorSlot.Availability);
        Assert.Equal(ModuleAvailabilityState.Available, curvesSlot.Availability);
        Assert.Equal("ALPHA-UI", curvesSlot.ModuleOwner);
        Assert.Equal(ModuleAvailabilityState.Locked, diagSlot.Availability);
    }

    [Fact]
    public void EditorLanguageSwitch_UpdatesAllDynamicTextWhilePreservingDraftsHashAndDirtyFlag()
    {
        CultureInfo originalCulture = CultureInfo.CurrentCulture;
        CultureInfo originalUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            CultureInfo.CurrentUICulture = new CultureInfo("de-DE");

            using ServiceProvider sp = BuildDesktopServices();
            ILocalizationService i18n = sp.GetRequiredService<ILocalizationService>();
            IActiveProjectWorkspace workspace = sp.GetRequiredService<IActiveProjectWorkspace>();
            DesktopEditorViewModel editor = workspace.Editor;

            editor.Section.ApplySt170Command.Execute(null);
            EditorValidationSummary frozen = editor.ValidateAndFreeze();
            Assert.True(frozen.IsValid);
            string hashBefore = frozen.FrozenSnapshot!.CanonicalInputHash;
            long versionBefore = workspace.EditVersion;
            bool dirtyBefore = workspace.IsDirty;

            // Switch zh-CN -> en -> zh-CN on valid frozen input
            i18n.SetLanguage(AppLanguage.ZhCn);
            string zhBanner = editor.InputValidationBanner;
            string zhPreview = editor.SectionPreview;
            string zhTitle = editor.Labels.ViewTitle;
            Assert.Contains("输入有效", zhBanner, StringComparison.Ordinal);
            Assert.Contains("网格预览", zhPreview, StringComparison.Ordinal);
            Assert.Contains("输入预览", zhTitle, StringComparison.Ordinal);

            i18n.SetLanguage(AppLanguage.En);
            string enBanner = editor.InputValidationBanner;
            string enPreview = editor.SectionPreview;
            string enTitle = editor.Labels.ViewTitle;
            Assert.Contains("INPUT VALID", enBanner, StringComparison.Ordinal);
            Assert.Contains("mesh preview", enPreview, StringComparison.Ordinal);
            Assert.Contains("Input preview", enTitle, StringComparison.Ordinal);

            // Invariants after switching language: hash, editVersion, dirty, process culture unchanged!
            Assert.Equal(hashBefore, editor.ValidationSummary.FrozenSnapshot!.CanonicalInputHash);
            Assert.Equal(versionBefore, workspace.EditVersion);
            Assert.Equal(dirtyBefore, workspace.IsDirty);
            Assert.Equal("de-DE", CultureInfo.CurrentCulture.Name);

            // Now enter incomplete / malformed numeric drafts and verify lossless preservation
            editor.Section.ThicknessText = "-";
            editor.Material.YoungsModulusText = "1,5";
            editor.Loading.MomentXText = "1.25e-";
            Assert.False(editor.IsInputValid);
            long draftVersion = workspace.EditVersion;
            bool draftDirty = workspace.IsDirty;

            i18n.SetLanguage(AppLanguage.ZhCn);
            Assert.Contains("输入无效", editor.InputValidationBanner, StringComparison.Ordinal);
            Assert.Equal("-", editor.Section.ThicknessText);
            Assert.Equal("1,5", editor.Material.YoungsModulusText);
            Assert.Equal("1.25e-", editor.Loading.MomentXText);
            Assert.Equal(draftVersion, workspace.EditVersion);
            Assert.Equal(draftDirty, workspace.IsDirty);

            i18n.SetLanguage(AppLanguage.En);
            Assert.Contains("INPUT INVALID", editor.InputValidationBanner, StringComparison.Ordinal);
            Assert.Equal("-", editor.Section.ThicknessText);
            Assert.Equal("1,5", editor.Material.YoungsModulusText);
            Assert.Equal("1.25e-", editor.Loading.MomentXText);
            Assert.Equal(draftVersion, workspace.EditVersion);
            Assert.Equal(draftDirty, workspace.IsDirty);
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
            CultureInfo.CurrentUICulture = originalUiCulture;
        }
    }

    [Fact]
    public void EditorLocks_RemainPermanentlyEnforcedAcrossLanguageSwitches()
    {
        using ServiceProvider sp = BuildDesktopServices();
        ILocalizationService i18n = sp.GetRequiredService<ILocalizationService>();
        DesktopEditorViewModel editor = sp.GetRequiredService<DesktopEditorViewModel>();
        IFsmAnalysisService analysisService = sp.GetRequiredService<IFsmAnalysisService>();

        foreach (AppLanguage lang in new[] { AppLanguage.ZhCn, AppLanguage.En, AppLanguage.ZhCn })
        {
            i18n.SetLanguage(lang);

            Assert.False(editor.IsSolverExecutionUnlocked);
            Assert.False(editor.RunSingleAnalysisCommand.CanExecute(null));
            Assert.False(editor.RunBatchAnalysisCommand.CanExecute(null));
            OperationResult<AnalysisResult> execAttempt = editor.TryRequestSolverExecution();
            Assert.False(execAttempt.IsSuccess);
            Assert.Contains(execAttempt.Diagnostics, d => d.Code == EditorDiagnosticCodes.SolverEntryLocked);

            Assert.True(editor.IsPrincipalAxisLocked);
            bool accepted = editor.Loading.TrySelectMomentAxisConvention(MomentAxisConvention.PrincipalAxes, out Diagnostic? a01Err);
            Assert.False(accepted);
            Assert.NotNull(a01Err);
            Assert.Equal(EditorDiagnosticCodes.PrincipalAxesLockedA01, a01Err!.Code);

            Assert.False(analysisService.GetCapabilityReport().IsRunnable);
            Assert.False(analysisService.GetCapabilityReport().CanBeUnlockedBySettings);
        }
    }

    [Fact]
    public void EditorResultInvalidation_MarksAttachedResultStaleOnEditAndUpdatesLocalizedLabels()
    {
        using ServiceProvider sp = BuildDesktopServices();
        ILocalizationService i18n = sp.GetRequiredService<ILocalizationService>();
        DesktopEditorViewModel editor = sp.GetRequiredService<DesktopEditorViewModel>();

        EditorValidationSummary frozen = editor.ValidateAndFreeze();
        Assert.True(frozen.IsValid);
        string inputHash = frozen.FrozenSnapshot!.CanonicalInputHash;

        AnalysisResult dummy = TestFixtureBuilder.CreateMinimalAnalysisResult(
            frozen.FrozenSnapshot.AnalysisInput.CaseId,
            inputHash,
            frozen.FrozenSnapshot.AnalysisInput.Mesh);

        editor.AttachResult(dummy, inputHash);
        i18n.SetLanguage(AppLanguage.ZhCn);
        Assert.Equal(EditorResultFreshness.Current, editor.ResultLifecycle.Freshness);
        Assert.Contains("当前有效", editor.ResultFreshnessLabel, StringComparison.Ordinal);

        // Edit wall thickness -> must invalidate attached result immediately
        editor.Section.ThicknessText = "4.5";
        Assert.Equal(EditorResultFreshness.Stale, editor.ResultLifecycle.Freshness);
        Assert.False(editor.ResultLifecycle.CanCarryForwardVerificationBadge);
        Assert.Contains("已过期", editor.ResultFreshnessLabel, StringComparison.Ordinal);
        Assert.Contains("已过期", editor.ResultLifecycleSummary, StringComparison.Ordinal);

        i18n.SetLanguage(AppLanguage.En);
        Assert.Contains("STALE", editor.ResultFreshnessLabel, StringComparison.Ordinal);
        Assert.Contains("STALE", editor.ResultLifecycleSummary, StringComparison.Ordinal);
    }
}
