using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using EasyEcs.Generator;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

// The analyzer page of the docs (guide/help/analyzer.mdx and .zh.mdx), which every diagnostic's help link opens: a section
// and an index row per declared id, none for an id no rule has, and the severity the page states is the rule's.
public partial class AnalyzerTests
{
    // The rules that lower or raise a report's severity by the case (their descriptor declares one of the two).
    private static readonly Dictionary<string, DiagnosticSeverity[]> PerCaseSeverities = new()
    {
        ["EECS055"] = [DiagnosticSeverity.Warning, DiagnosticSeverity.Info],
        ["EECS069"] = [DiagnosticSeverity.Warning, DiagnosticSeverity.Info],
        ["EECS107"] = [DiagnosticSeverity.Warning, DiagnosticSeverity.Info],
        ["EECS109"] = [DiagnosticSeverity.Warning, DiagnosticSeverity.Info],
        ["EECS129"] = [DiagnosticSeverity.Error, DiagnosticSeverity.Warning],
    };

    [TestCase("analyzer.mdx", new[] { "Error", "Warning", "Info" }, new[] { "Error", "Warning", "Suggestion (Info)", "Info" })]
    [TestCase("analyzer.zh.mdx", new[] { "错误", "警告", "信息" }, new[] { "错误", "警告", "建议（信息级别）", "信息" })]
    public void TheAnalyzerPageHasEveryRuleWithItsSeverity(string file, string[] table, string[] heading)
    {
        var root = TestContext.CurrentContext.TestDirectory;
        while (!Directory.Exists(Path.Combine(root, "docs", "content"))) root = Path.GetDirectoryName(root)!;
        var page = File.ReadAllText(Path.Combine(root, "docs", "content", "guide", "help", file)).ReplaceLineEndings("\n");
        var rules = EasyEcsAnalyzer.All.SelectMany(a => a.SupportedDiagnostics).ToLookup(d => d.Id, d => d.DefaultSeverity);
        var ids = rules.Select(r => r.Key).Order().ToArray();

        var sections = Regex.Matches(page, @"^## (EECS\d+) \[#(eecs\d+)\]$", RegexOptions.Multiline);
        Assert.That(sections.Select(m => m.Groups[1].Value).Order(), Is.EqualTo(ids), "a section per declared id");
        Assert.That(sections.Select(m => m.Groups[2].Value), Is.EqualTo(sections.Select(m => m.Groups[1].Value.ToLowerInvariant())), "anchors");
        var rows = Regex.Matches(page, @"^\| \[(EECS\d+)\]\(#eecs\d+\) \| ([^|]+) \|", RegexOptions.Multiline);
        Assert.That(rows.Select(m => m.Groups[1].Value).Order(), Is.EqualTo(ids), "an index row per declared id");

        var words = new Dictionary<string, DiagnosticSeverity>
        {
            [table[0]] = DiagnosticSeverity.Error, [table[1]] = DiagnosticSeverity.Warning, [table[2]] = DiagnosticSeverity.Info,
        };
        Assert.Multiple(() =>
        {
            foreach (Match row in rows)
                Check(row.Groups[1].Value, row.Groups[2].Value.Split(" / ").Select(w => words[w]), "the index");

            foreach (var id in ids)
            {
                // The sentence after the section's bold title: "Error.", "Warning or suggestion (Info), depending on the code.", ...
                var section = page[page.IndexOf($"\n## {id} [", StringComparison.Ordinal)..];
                var stated = Regex.Match(section, @"^\*\*.+?\*\*\s*((?:.|\n(?!\n))*?)[.。]", RegexOptions.Multiline).Groups[1].Value;
                var found = new List<DiagnosticSeverity>();
                if (stated.Contains(heading[0], StringComparison.OrdinalIgnoreCase)) found.Add(DiagnosticSeverity.Error);
                if (stated.Contains(heading[1], StringComparison.OrdinalIgnoreCase)) found.Add(DiagnosticSeverity.Warning);
                if (stated.Contains(heading[2], StringComparison.OrdinalIgnoreCase) || stated == heading[3]) found.Add(DiagnosticSeverity.Info);
                Check(id, found, $"its section ('{stated}')");
            }
        });

        void Check(string id, IEnumerable<DiagnosticSeverity> stated, string where)
        {
            var expected = PerCaseSeverities.TryGetValue(id, out var both) ? both : rules[id].Distinct().ToArray();
            Assert.That(stated, Is.EquivalentTo(expected), $"{file}: {id} in {where}");
            Assert.That(expected, Is.SupersetOf(rules[id].Distinct()), $"{id}: a descriptor's default severity");
        }
    }
}
