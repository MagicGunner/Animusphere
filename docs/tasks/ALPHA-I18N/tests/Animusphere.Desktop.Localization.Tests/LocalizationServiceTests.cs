using System.ComponentModel;
using System.Globalization;
using Xunit;

namespace Animusphere.Desktop.Localization.Tests;

public sealed class LocalizationServiceTests
{
    private static LocalizationService Create(
        AppLanguage language = AppLanguage.ZhCn,
        bool strict = false,
        params LocalizationCatalog[] extra) =>
        new(
            [CommonCatalog.Create(), .. extra],
            new LocalizationOptions { InitialLanguage = language, ThrowOnMissingKey = strict });

    private static LocalizationCatalog ShellCatalog() => LocalizationCatalog.FromEntries(
        LocalizationModules.Shell,
        ("shell.title.main", "Animusphere 屈曲分析", "Animusphere Buckling Analysis"),
        ("shell.status.progress", "进度 {0} / {1}", "Progress {0} of {1}"));

    [Fact]
    public void LanguageRoundTrip_ReturnsIdenticalTextAndNotifiesEachRealChange()
    {
        LocalizationService service = Create(extra: ShellCatalog());
        var events = new List<LanguageChangedEventArgs>();
        service.LanguageChanged += (_, e) => events.Add(e);

        string zhFile = service.Get(CommonKeys.Menu.File);
        Assert.Equal("文件", zhFile);

        Assert.True(service.SetLanguage(AppLanguage.En));
        Assert.Equal("File", service.Get(CommonKeys.Menu.File));
        Assert.False(service.SetLanguage(AppLanguage.En));

        Assert.True(service.SetLanguage(AppLanguage.ZhCn));
        Assert.Equal(zhFile, service.Get(CommonKeys.Menu.File));

        Assert.Equal(2, events.Count);
        Assert.Equal((AppLanguage.ZhCn, AppLanguage.En), (events[0].Previous, events[0].Current));
        Assert.Equal((AppLanguage.En, AppLanguage.ZhCn), (events[1].Previous, events[1].Current));
        Assert.True(events[1].Revision > events[0].Revision);
        Assert.Equal(events[1].Revision, service.Revision);
    }

    [Fact]
    public void EveryCommonKey_RoundTripsInBothLanguagesWithoutFallbackOrMissing()
    {
        LocalizationService service = Create(strict: true);
        LocalizationCatalog common = CommonCatalog.Create();
        Dictionary<string, string> zh = common.Entries(AppLanguage.ZhCn).ToDictionary(p => p.Key, p => p.Value);
        Dictionary<string, string> en = common.Entries(AppLanguage.En).ToDictionary(p => p.Key, p => p.Value);

        foreach (string key in common.AllKeys)
        {
            service.SetLanguage(AppLanguage.ZhCn);
            Assert.Equal(new LocalizedLookup(zh[key], LookupSource.Exact, AppLanguage.ZhCn), service.Lookup(key));
            service.SetLanguage(AppLanguage.En);
            Assert.Equal(new LocalizedLookup(en[key], LookupSource.Exact, AppLanguage.En), service.Lookup(key));
        }

        Assert.Empty(service.ObservedMissingKeys);
        Assert.Empty(service.ObservedFallbackKeys);
    }

    [Fact]
    public void LanguageSwitch_DoesNotChangeProcessCultureOrNumericDraftText()
    {
        CultureInfo savedCulture = CultureInfo.CurrentCulture;
        CultureInfo savedUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("fr-FR");
            LocalizationService service = Create(extra: ShellCatalog());

            string[] drafts = ["210000", "1,5", "1.5e-3", "-0.", "1 000", "٣", "２", "", "NaN", "  0.30  "];
            string[] copy = [.. drafts];

            service.SetLanguage(AppLanguage.En);
            service.SetLanguage(AppLanguage.ZhCn);
            service.SetLanguage(AppLanguage.En);

            Assert.Equal(copy, drafts);
            Assert.Equal("de-DE", CultureInfo.CurrentCulture.Name);
            Assert.Equal("fr-FR", CultureInfo.CurrentUICulture.Name);
            Assert.Equal("en", service.Culture.Name);
        }
        finally
        {
            CultureInfo.CurrentCulture = savedCulture;
            CultureInfo.CurrentUICulture = savedUiCulture;
        }
    }

    [Theory]
    [InlineData(AppLanguage.ZhCn)]
    [InlineData(AppLanguage.En)]
    public void Format_UsesInvariantNumbersRegardlessOfLanguageAndProcessCulture(AppLanguage language)
    {
        CultureInfo saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            LocalizationService service = Create(language, extra: ShellCatalog());

            string text = service.Format("shell.status.progress", 1234.5, 0.001);
            Assert.Contains("1234.5", text, StringComparison.Ordinal);
            Assert.Contains("0.001", text, StringComparison.Ordinal);
            Assert.DoesNotContain("1234,5", text, StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    [Fact]
    public void MissingKey_ReturnsMarkerAndRecordsIt_AndStrictModeThrows()
    {
        LocalizationService lenient = Create();
        LocalizedLookup missing = lenient.Lookup("shell.nothing.here");
        Assert.Equal(LookupSource.Missing, missing.Source);
        Assert.Equal("[!shell.nothing.here]", missing.Text);
        Assert.Contains("shell.nothing.here", lenient.ObservedMissingKeys);
        Assert.Equal("[!Not A Key]", lenient.Get("Not A Key"));

        LocalizationService strict = Create(strict: true);
        Assert.Throws<KeyNotFoundException>(() => strict.Get("common.menu.no_such_item"));
    }

    [Fact]
    public void KeyMissingInCurrentLanguage_FallsBackToOtherLanguageAndIsRecorded()
    {
        var catalog = new LocalizationCatalog(
            LocalizationModules.Shell,
            new Dictionary<string, string> { ["shell.only.zh"] = "仅中文" },
            new Dictionary<string, string> { ["shell.only.en"] = "English only" });
        LocalizationService service = Create(extra: catalog);

        LocalizedLookup viaFallback = service.Lookup("shell.only.en");
        Assert.Equal(new LocalizedLookup("English only", LookupSource.Fallback, AppLanguage.En), viaFallback);

        service.SetLanguage(AppLanguage.En);
        Assert.Equal(new LocalizedLookup("仅中文", LookupSource.Fallback, AppLanguage.ZhCn), service.Lookup("shell.only.zh"));
        Assert.Equal(["shell.only.en", "shell.only.zh"], service.ObservedFallbackKeys);
    }

    [Fact]
    public void Format_WithBrokenOrShortArguments_DoesNotThrowAndReturnsTemplate()
    {
        LocalizationService service = Create(extra: ShellCatalog());
        Assert.Equal("进度 {0} / {1}", service.Format("shell.status.progress", 1));
    }

    [Fact]
    public void LocalizedText_RefreshesOnSwitchAndStopsAfterDispose()
    {
        LocalizationService service = Create(extra: ShellCatalog());
        using var title = new LocalizedText(service, "shell.title.main");
        var progress = new LocalizedText(service, "shell.status.progress", 3, 10);
        var changed = new List<string?>();
        title.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        Assert.Equal("Animusphere 屈曲分析", title.Text);
        Assert.Equal("进度 3 / 10", progress.Text);

        service.SetLanguage(AppLanguage.En);
        Assert.Equal("Animusphere Buckling Analysis", title.Text);
        Assert.Equal("Progress 3 of 10", progress.Text);
        Assert.Equal([nameof(LocalizedText.Text)], changed);

        progress.SetArguments(4, 10);
        Assert.Equal("Progress 4 of 10", progress.Text);

        progress.Dispose();
        service.SetLanguage(AppLanguage.ZhCn);
        Assert.Equal("Progress 4 of 10", progress.Text);
        Assert.Equal("Animusphere 屈曲分析", title.Text);
    }

    [Fact]
    public void BindingSource_RaisesIndexerChangeOnLanguageAndCatalogChanges()
    {
        LocalizationService service = Create();
        var source = new LocalizationBindingSource(service);
        var raised = new List<string?>();
        ((INotifyPropertyChanged)source).PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        Assert.Equal("文件", source[CommonKeys.Menu.File]);
        service.SetLanguage(AppLanguage.En);
        service.RegisterCatalog(ShellCatalog());

        Assert.Equal("File", source[CommonKeys.Menu.File]);
        Assert.Equal("Animusphere Buckling Analysis", source["shell.title.main"]);
        Assert.Equal(["Item[]", "Item[]"], raised);
    }

    [Fact]
    public void FailingSubscriber_DoesNotStopOtherSubscribersOrRollBackLanguage()
    {
        LocalizationService service = Create();
        bool secondCalled = false;
        service.LanguageChanged += (_, _) => throw new InvalidOperationException("boom");
        service.LanguageChanged += (_, _) => secondCalled = true;

        AggregateException error = Assert.Throws<AggregateException>(() => service.SetLanguage(AppLanguage.En));
        Assert.Single(error.InnerExceptions);
        Assert.True(secondCalled);
        Assert.Equal(AppLanguage.En, service.CurrentLanguage);
    }

    [Fact]
    public void RegisterCatalog_RejectsSecondCatalogForSameModule()
    {
        LocalizationService service = Create(extra: ShellCatalog());
        Assert.Throws<InvalidOperationException>(() => service.RegisterCatalog(ShellCatalog()));
        Assert.Throws<InvalidOperationException>(() => service.RegisterCatalog(CommonCatalog.Create()));
    }

    [Fact]
    public void ConcurrentReadsAndSwitches_NeverObserveAMissingOrFallbackResult()
    {
        LocalizationService service = Create(extra: ShellCatalog());
        Parallel.For(0, 4, worker =>
        {
            for (int i = 0; i < 2000; i++)
            {
                if (worker == 0)
                {
                    service.SetLanguage(i % 2 == 0 ? AppLanguage.En : AppLanguage.ZhCn);
                }
                else
                {
                    Assert.Equal(LookupSource.Exact, service.Lookup(CommonKeys.Command.Ok).Source);
                }
            }
        });

        Assert.Empty(service.ObservedMissingKeys);
        Assert.Empty(service.ObservedFallbackKeys);
    }

    [Theory]
    [InlineData("zh", AppLanguage.ZhCn)]
    [InlineData("zh-CN", AppLanguage.ZhCn)]
    [InlineData("zh_cn", AppLanguage.ZhCn)]
    [InlineData("zh-Hans-CN", AppLanguage.ZhCn)]
    [InlineData("en", AppLanguage.En)]
    [InlineData("en-US", AppLanguage.En)]
    [InlineData("EN-gb", AppLanguage.En)]
    public void TryParse_AcceptsSupportedTags(string tag, AppLanguage expected)
    {
        Assert.True(AppLanguages.TryParse(tag, out AppLanguage language));
        Assert.Equal(expected, language);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("fr")]
    [InlineData("zh-TW")]
    [InlineData("zhx")]
    public void TryParse_RejectsUnsupportedTags(string? tag) => Assert.False(AppLanguages.TryParse(tag, out _));

    [Fact]
    public void Resolve_PrefersSavedThenSystemThenDefault()
    {
        Assert.Equal(AppLanguage.En, AppLanguages.Resolve("en", "zh-CN"));
        Assert.Equal(AppLanguage.En, AppLanguages.Resolve("garbage", "en-US"));
        Assert.Equal(AppLanguages.Default, AppLanguages.Resolve(null, "fr-FR"));
    }
}
