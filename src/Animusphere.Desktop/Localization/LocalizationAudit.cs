using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Animusphere.Desktop.Localization;

public enum LocalizationIssueKind
{
    MissingInZhCn = 0,
    MissingInEn = 1,
    EmptyValue = 2,
    PlaceholderMismatch = 3,
    MalformedPlaceholder = 4
}

public sealed record LocalizationIssue(LocalizationIssueKind Kind, string Key, string Detail);

/// <summary>Result of a missing-key / consistency check over all registered catalogs.</summary>
public sealed class LocalizationAudit
{
    public LocalizationAudit(IReadOnlyList<string> modules, int keyCount, IReadOnlyList<LocalizationIssue> issues)
    {
        Modules = modules;
        KeyCount = keyCount;
        Issues = issues;
    }

    public IReadOnlyList<string> Modules { get; }

    public int KeyCount { get; }

    public IReadOnlyList<LocalizationIssue> Issues { get; }

    public bool IsClean => Issues.Count == 0;

    public override string ToString()
    {
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"{KeyCount} keys, {Modules.Count} modules, {Issues.Count} issues");
        foreach (LocalizationIssue issue in Issues)
        {
            text.Append(CultureInfo.InvariantCulture, $"{Environment.NewLine}  {issue.Kind}: {issue.Key} ({issue.Detail})");
        }

        return text.ToString();
    }

    internal static LocalizationAudit Run(IEnumerable<LocalizationCatalog> catalogs)
    {
        var issues = new List<LocalizationIssue>();
        var modules = new List<string>();
        int keyCount = 0;

        foreach (LocalizationCatalog catalog in catalogs.OrderBy(c => c.Module, StringComparer.Ordinal))
        {
            modules.Add(catalog.Module);
            IReadOnlyDictionary<string, string> zhCn = catalog.Entries(AppLanguage.ZhCn);
            IReadOnlyDictionary<string, string> en = catalog.Entries(AppLanguage.En);

            foreach (string key in catalog.AllKeys.Order(StringComparer.Ordinal))
            {
                keyCount++;
                bool hasZh = zhCn.TryGetValue(key, out string? zh);
                bool hasEn = en.TryGetValue(key, out string? english);

                if (!hasZh)
                {
                    issues.Add(new LocalizationIssue(LocalizationIssueKind.MissingInZhCn, key, "key exists only in en"));
                }

                if (!hasEn)
                {
                    issues.Add(new LocalizationIssue(LocalizationIssueKind.MissingInEn, key, "key exists only in zh-CN"));
                }

                CheckValue(issues, key, "zh-CN", zh);
                CheckValue(issues, key, "en", english);

                if (hasZh && hasEn && TryGetPlaceholders(zh!, out SortedSet<int>? zhSet) &&
                    TryGetPlaceholders(english!, out SortedSet<int>? enSet) && !zhSet.SetEquals(enSet))
                {
                    issues.Add(new LocalizationIssue(
                        LocalizationIssueKind.PlaceholderMismatch,
                        key,
                        $"zh-CN {{{string.Join(",", zhSet)}}} vs en {{{string.Join(",", enSet)}}}"));
                }
            }
        }

        return new LocalizationAudit(modules, keyCount, issues);
    }

    private static void CheckValue(List<LocalizationIssue> issues, string key, string language, string? value)
    {
        if (value is null)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(value))
        {
            issues.Add(new LocalizationIssue(LocalizationIssueKind.EmptyValue, key, $"{language} value is empty"));
        }
        else if (!TryGetPlaceholders(value, out _))
        {
            issues.Add(new LocalizationIssue(LocalizationIssueKind.MalformedPlaceholder, key, $"{language} has a malformed placeholder"));
        }
    }

    private static bool TryGetPlaceholders(string value, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out SortedSet<int>? indices)
    {
        indices = new SortedSet<int>();
        string unescaped = value.Replace("{{", string.Empty, StringComparison.Ordinal).Replace("}}", string.Empty, StringComparison.Ordinal);
        foreach (Match match in PlaceholderRegex.Matches(unescaped))
        {
            indices.Add(int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture));
        }

        object?[] probe = new object?[indices.Count == 0 ? 0 : indices.Max + 1];
        Array.Fill(probe, 0);
        try
        {
            _ = string.Format(CultureInfo.InvariantCulture, value, probe);
            return true;
        }
        catch (FormatException)
        {
            indices = null;
            return false;
        }
    }

    private static readonly Regex PlaceholderRegex =
        new(@"\{(\d+)(?:[,:][^{}]*)?\}", RegexOptions.CultureInvariant | RegexOptions.Compiled);
}
