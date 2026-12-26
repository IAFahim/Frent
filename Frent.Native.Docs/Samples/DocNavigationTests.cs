using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Frent.Native.Docs;

/// <summary>
/// Keeps the navigation of docs/native in step with one list of pages: the "On this page" list under each title, the
/// previous and next links at the bottom of each page, the docfx menu (docs/native/toc.yml), and the page lists in
/// docs/native/index.md and the READMEs. With FRENT_DOCS_UPDATE=1 the test writes them first.
/// </summary>
public class DocNavigationTests
{
    // Reading order. The title of each page is its first line.
    static readonly (string Section, string File, string Summary)[] Pages =
    {
        ("Start here", "index.md", "what Frent.Native is, when to use it, and its status"),
        ("Start here", "installation.md", "reference the library on .NET, or install the Unity package"),
        ("Start here", "getting-started.md", "a world, entities, a query and a job, step by step"),
        ("Start here", "concepts.md", "archetypes, chunks, entity handles, versions, threads and limits"),
        ("Guides", "components.md", "tags, enableable components, buffers, shared, chunk and cleanup components"),
        ("Guides", "queries.md", "building queries, typed queries, change filters, singletons and bulk changes"),
        ("Guides", "jobs.md", "per-entity and per-chunk jobs, parallel and async jobs, lookups, the IJobEntity generator"),
        ("Guides", "command-buffers.md", "deferred structural changes from the main thread and from jobs"),
        ("Guides", "systems.md", "systems, the scheduler, groups, ordering and playback points"),
        ("Guides", "job-safety.md", "the checks a Debug build makes, and what they miss"),
        ("Guides", "prefabs-and-blobs.md", "prefabs, linked entity groups and read-only blob assets"),
        ("Guides", "transforms.md", "the transform hierarchy and its math types"),
        ("Guides", "serialization.md", "saving and loading a world or part of one"),
        ("Unity", "unity-entities.md", "write once in modern unmanaged Unity 7 ECS syntax and run unchanged on Unity 7 Burst and .NET 10"),
        ("Unity", "unity.md", "the com.frent.native package: scheduling, systems, Burst rules, Editor safety"),
        ("Reference", "performance.md", "measured numbers from the result files in the repository"),
        ("Reference", "migration.md", "moving code from managed Frent to Frent.Native"),
        ("Reference", "api-reference.md", "every public type and member"),
    };

    const string OnThisPageStart = "<!-- on-this-page -->";
    const string OnThisPageEnd = "<!-- /on-this-page -->";
    const string PagerStart = "<!-- pager -->";
    const string ListStart = "<!-- native-doc-pages -->";
    const string ListEnd = "<!-- /native-doc-pages -->";

    static string RepoRoot
    {
        get
        {
            string dir = AppContext.BaseDirectory;
            while (dir != null && !File.Exists(Path.Combine(dir, "Frent.slnx")))
                dir = Path.GetDirectoryName(dir);
            return dir ?? throw new InvalidOperationException("Frent.slnx not found above " + AppContext.BaseDirectory);
        }
    }

    static string DocsDir => Path.Combine(RepoRoot, "docs", "native");
    static bool Update => Environment.GetEnvironmentVariable("FRENT_DOCS_UPDATE") == "1";

    static string[] ReadLines(string path) => File.ReadAllText(path).Replace("\r\n", "\n").Split('\n');

    static string Title(string file) => file == "index.md"
        ? "Overview"
        : ReadLines(Path.Combine(DocsDir, file))[0].TrimStart('#', ' ');

    [Test]
    public void EveryPageIsListed()
    {
        string[] onDisk = Directory.GetFiles(DocsDir, "*.md").Select(Path.GetFileName).OrderBy(f => f).ToArray();
        Assert.That(Pages.Select(p => p.File).OrderBy(f => f), Is.EqualTo(onDisk));
    }

    [Test]
    public void EveryPageHasItsNavigation()
    {
        var problems = new List<string>();
        for (int i = 0; i < Pages.Length; i++)
        {
            string path = Path.Combine(DocsDir, Pages[i].File);
            string current = File.ReadAllText(path).Replace("\r\n", "\n");
            string wanted = WithNavigation(Pages[i].File, current, i);
            if (wanted == current) continue;
            if (Update) File.WriteAllText(path, wanted);
            else problems.Add(Pages[i].File + ": navigation out of date");
        }
        Assert.That(problems, Is.Empty, "Run FRENT_DOCS_UPDATE=1 dotnet test Frent.Native.Docs/Samples\n" + string.Join("\n", problems));
    }

    [Test]
    public void MenuAndPageListsAreCurrent()
    {
        var problems = new List<string>();
        Check(Path.Combine(DocsDir, "toc.yml"), _ => Toc(), problems);
        Check(Path.Combine(DocsDir, "index.md"), s => ReplaceList(s, ""), problems);
        Check(Path.Combine(RepoRoot, "README.md"), s => ReplaceList(s, "docs/native/"), problems);
        Check(Path.Combine(RepoRoot, "Frent.Native", "README.md"), s => ReplaceList(s, "../docs/native/"), problems);
        Check(Path.Combine(RepoRoot, "Frent.Native.Docs", "README.md"), s => ReplaceList(s, "../docs/native/"), problems);
        Assert.That(problems, Is.Empty, "Run FRENT_DOCS_UPDATE=1 dotnet test Frent.Native.Docs/Samples\n" + string.Join("\n", problems));
    }

    static void Check(string path, Func<string, string> make, List<string> problems)
    {
        string current = File.ReadAllText(path).Replace("\r\n", "\n");
        string wanted = make(current);
        if (wanted == current) return;
        if (Update) File.WriteAllText(path, wanted);
        else problems.Add(Path.GetRelativePath(RepoRoot, path) + " out of date");
    }

    static string Toc()
    {
        var sb = new StringBuilder();
        sb.Append("# Written by Frent.Native.Docs/Samples/DocNavigationTests.cs. Change the page list there.\n");
        foreach (var section in Pages.GroupBy(p => p.Section))
        {
            sb.Append("- name: ").Append(section.Key).Append('\n');
            sb.Append("  items:\n");
            foreach (var page in section)
            {
                sb.Append("  - name: ").Append(YamlScalar(Title(page.File))).Append('\n');
                sb.Append("    href: ").Append(page.File).Append('\n');
            }
        }
        return sb.ToString();
    }

    static string YamlScalar(string value)
        => value.Contains(": ") || value.StartsWith('"') || value.StartsWith('\'')
            ? "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""
            : value;

    static string ReplaceList(string text, string prefix)
    {
        int start = text.IndexOf(ListStart, StringComparison.Ordinal);
        int end = text.IndexOf(ListEnd, StringComparison.Ordinal);
        if (start < 0 || end < start)
            throw new InvalidOperationException($"no {ListStart} ... {ListEnd} block");
        var sb = new StringBuilder(ListStart).Append('\n');
        foreach (var section in Pages.GroupBy(p => p.Section))
        {
            sb.Append('\n').Append("**").Append(section.Key).Append("**\n\n");
            foreach (var page in section)
                sb.Append("- [").Append(Title(page.File)).Append("](").Append(prefix).Append(page.File).Append("): ")
                  .Append(page.Summary).Append('\n');
        }
        sb.Append('\n');
        return text[..start] + sb + text[end..];
    }

    static string WithNavigation(string file, string text, int index)
    {
        List<string> lines = text.Split('\n').ToList();

        // Take out what an earlier run wrote.
        int pager = lines.IndexOf(PagerStart);
        if (pager >= 0) lines.RemoveRange(pager, lines.Count - pager);
        int otp = lines.IndexOf(OnThisPageStart);
        if (otp >= 0)
        {
            int otpEnd = lines.IndexOf(OnThisPageEnd, otp);
            lines.RemoveRange(otp, otpEnd - otp + 1);
            if (otp < lines.Count && lines[otp].Length == 0) lines.RemoveAt(otp);
        }
        while (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);

        // "On this page" under the title. The API reference has its own list of types.
        if (file != "api-reference.md")
        {
            List<string> headings = Headings(lines);
            if (headings.Count > 1)
            {
                var block = new List<string> { OnThisPageStart, "**On this page:**", "" };
                var used = new Dictionary<string, int>();
                foreach (string h in headings)
                    block.Add($"- [{h.Replace("`", "")}](#{Slug(h, used)})");
                block.Add(OnThisPageEnd);
                block.Add("");
                int insert = 1;
                while (insert < lines.Count && lines[insert].Length == 0) insert++;
                lines.InsertRange(insert, block);
            }
        }

        // Previous and next at the bottom.
        var parts = new List<string>();
        if (index > 0) parts.Add($"Previous: [{Title(Pages[index - 1].File)}]({Pages[index - 1].File})");
        if (index != 0) parts.Add("[All pages](index.md)");
        if (index < Pages.Length - 1) parts.Add($"Next: [{Title(Pages[index + 1].File)}]({Pages[index + 1].File})");
        lines.Add("");
        lines.Add(PagerStart);
        lines.Add("");
        lines.Add("---");
        lines.Add("");
        lines.Add(string.Join(" · ", parts));
        lines.Add("");
        return string.Join("\n", lines);
    }

    static List<string> Headings(List<string> lines)
    {
        var result = new List<string>();
        bool fenced = false;
        foreach (string line in lines)
        {
            if (line.TrimStart().StartsWith("```")) { fenced = !fenced; continue; }
            if (!fenced && line.StartsWith("## ")) result.Add(line[3..].Trim());
        }
        return result;
    }

    // GitHub's heading ids: lower case, punctuation dropped, spaces to hyphens, repeats numbered.
    static string Slug(string heading, Dictionary<string, int> used)
    {
        string s = Regex.Replace(heading.ToLowerInvariant(), @"[^\p{L}\p{Nd} _-]", "").Replace(' ', '-');
        if (used.TryGetValue(s, out int n)) { used[s] = n + 1; return s + "-" + (n + 1); }
        used[s] = 0;
        return s;
    }
}
