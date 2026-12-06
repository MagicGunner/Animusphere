using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Animusphere.Desktop.Localization.Tests;

public sealed class CatalogAndAuditTests
{
    [Fact]
    public void ShippedCommonCatalog_IsCleanUnderAudit()
    {
        var service = new LocalizationService([CommonCatalog.Create()]);
        LocalizationAudit audit = service.Audit();

        Assert.True(audit.IsClean, audit.ToString());
        Assert.True(audit.KeyCount >= 90, $"Unexpected key count {audit.KeyCount}.");
        Assert.Equal([LocalizationModules.Common], audit.Modules);
    }

    [Fact]
    public void EveryCommonKeysConstant_ExistsInBothLanguages()
    {
        LocalizationCatalog common = CommonCatalog.Create();
        string[] constants = [.. EnumerateConstants(typeof(CommonKeys))];

        Assert.NotEmpty(constants);
        foreach (string key in constants)
        {
            Assert.True(LocalizationKeys.IsValid(key), $"Invalid key grammar: {key}");
            Assert.True(common.Entries(AppLanguage.ZhCn).ContainsKey(key), $"zh-CN missing {key}");
            Assert.True(common.Entries(AppLanguage.En).ContainsKey(key), $"en missing {key}");
        }

        // The reverse direction: no catalog entry without a typed constant (except error keys derived from codes).
        string[] untyped = [.. common.AllKeys.Except(constants, StringComparer.Ordinal)
            .Where(k => !k.StartsWith("common.error.", StringComparison.Ordinal))];
        Assert.Empty(untyped);
    }

    [Fact]
    public void EveryCommonErrorCode_HasAMessageInBothLanguages()
    {
        LocalizationCatalog common = CommonCatalog.Create();
        foreach (string code in CommonKeys.Error.AllCodes)
        {
            string key = CommonKeys.Error.KeyFor(code);
            Assert.True(common.Entries(AppLanguage.ZhCn).ContainsKey(key), $"zh-CN missing {key}");
            Assert.True(common.Entries(AppLanguage.En).ContainsKey(key), $"en missing {key}");
        }

        Assert.Equal(
            CommonKeys.Error.AllCodes.Count,
            common.AllKeys.Count(k => k.StartsWith("common.error.", StringComparison.Ordinal)));
    }

    [Fact]
    public void Audit_ReportsMissingEmptyAndPlaceholderProblems()
    {
        var zh = new Dictionary<string, string>
        {
            ["shell.audit.only_zh"] = "仅中文",
            ["shell.audit.empty"] = " ",
            ["shell.audit.count"] = "共 {0} 项",
            ["shell.audit.broken"] = "坏的 {0",
            ["shell.audit.fine"] = "{0}/{1} 项 {{原样}}"
        };
        var en = new Dictionary<string, string>
        {
            ["shell.audit.only_en"] = "English only",
            ["shell.audit.empty"] = "Empty zh",
            ["shell.audit.count"] = "{0} of {1} items",
            ["shell.audit.broken"] = "broken {0}",
            ["shell.audit.fine"] = "{1} of {0} items {{literal}}"
        };

        LocalizationAudit audit = new LocalizationService(
            [new LocalizationCatalog(LocalizationModules.Shell, zh, en)]).Audit();

        Assert.False(audit.IsClean);
        HashSet<(LocalizationIssueKind, string)> found = [.. audit.Issues.Select(i => (i.Kind, i.Key))];
        Assert.Contains((LocalizationIssueKind.MissingInEn, "shell.audit.only_zh"), found);
        Assert.Contains((LocalizationIssueKind.MissingInZhCn, "shell.audit.only_en"), found);
        Assert.Contains((LocalizationIssueKind.EmptyValue, "shell.audit.empty"), found);
        Assert.Contains((LocalizationIssueKind.PlaceholderMismatch, "shell.audit.count"), found);
        Assert.Contains((LocalizationIssueKind.MalformedPlaceholder, "shell.audit.broken"), found);
        Assert.DoesNotContain(found, f => f.Item2 == "shell.audit.fine");
    }

    [Theory]
    [InlineData("unknown", "x.y.z")]
    [InlineData("shell", "other.group.name")]
    [InlineData("shell", "shell.name")]
    [InlineData("shell", "Shell.Group.Name")]
    [InlineData("shell", "shell.group.中文")]
    public void Catalog_RejectsInvalidOrForeignKeys(string module, string key)
    {
        Assert.ThrowsAny<ArgumentException>(() => LocalizationCatalog.FromEntries(module, (key, "a", "b")));
    }

    [Fact]
    public void Catalog_RejectsDuplicateKeysAndCopiesInput()
    {
        Assert.Throws<ArgumentException>(() => LocalizationCatalog.FromEntries(
            LocalizationModules.Shell,
            ("shell.a.b", "1", "1"),
            ("shell.a.b", "2", "2")));

        var source = new Dictionary<string, string> { ["shell.a.b"] = "x" };
        var catalog = new LocalizationCatalog(LocalizationModules.Shell, source, source);
        source["shell.a.c"] = "added later";
        Assert.Single(catalog.AllKeys);
    }

    [Fact]
    public void ErrorCodeMapping_IsDeterministicAndAcceptsExistingEditorCodes()
    {
        Assert.Equal(
            "editor.error.editor_invalid_number",
            LocalizationKeys.ForErrorCode(LocalizationModules.Editor, "EDITOR_INVALID_NUMBER"));
        Assert.Throws<ArgumentException>(() => LocalizationKeys.ForErrorCode(LocalizationModules.Editor, "bad code"));
        Assert.Throws<ArgumentException>(() => LocalizationKeys.ForErrorCode("nope", "A_B"));

        string editorCodes = File.ReadAllText(Path.Combine(
            SourceLocator.DesktopRoot, "Editor", "EditorDiagnosticCodes.cs"));
        MatchCollection matches = Regex.Matches(editorCodes, "public const string \\w+ = \"(EDITOR_[A-Z0-9_]+)\";");
        Assert.True(matches.Count >= 15);
        foreach (Match match in matches)
        {
            string key = LocalizationKeys.ForErrorCode(LocalizationModules.Editor, match.Groups[1].Value);
            Assert.True(LocalizationKeys.IsValid(key), key);
        }
    }

    [Fact]
    public void DependencyInjection_BuildsWithValidationAndSharesOneServiceWithModuleCatalogs()
    {
        var services = new ServiceCollection();
        services.AddDesktopLocalization(o => o.InitialLanguage = AppLanguage.En);
        services.AddLocalizationCatalog(LocalizationCatalog.FromEntries(
            LocalizationModules.Shell, ("shell.title.main", "主窗口", "Main window")));

        using ServiceProvider provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        ILocalizationService service = provider.GetRequiredService<ILocalizationService>();

        Assert.Same(service, provider.GetRequiredService<ILocalizationService>());
        Assert.Equal(AppLanguage.En, service.CurrentLanguage);
        Assert.Equal("Main window", service.Get("shell.title.main"));
        Assert.Equal("Save", service.Get(CommonKeys.Menu.FileSave));
        Assert.True(service.Audit().IsClean);
        Assert.Same(provider.GetRequiredService<LocalizationBindingSource>(), provider.GetRequiredService<LocalizationBindingSource>());
    }

    private static IEnumerable<string> EnumerateConstants(Type type)
    {
        foreach (FieldInfo field in type.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
        {
            if (field.IsLiteral && field.GetRawConstantValue() is string value && value.Contains('.'))
            {
                yield return value;
            }
        }

        foreach (Type nested in type.GetNestedTypes(BindingFlags.Public))
        {
            foreach (string value in EnumerateConstants(nested))
            {
                yield return value;
            }
        }
    }
}
