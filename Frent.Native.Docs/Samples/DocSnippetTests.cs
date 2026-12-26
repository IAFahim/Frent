using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Frent.Native.Docs;

/// <summary>
/// Every csharp block in docs/native follows a line <c>&lt;!-- snippet: File.cs#region --&gt;</c> and must equal that
/// region of the file (relative to this folder), without its common indentation. <c>//#region</c> marks one too, for files
/// whose own source generator stumbles over the real directive. With FRENT_DOCS_UPDATE=1 the test
/// writes the regions into the pages first.
/// </summary>
public class DocSnippetTests
{
    static readonly Regex Marker = new(@"^<!-- snippet: (?<file>[^#\s]+)#(?<region>[\w-]+) -->$");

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

    static string SamplesDir => Path.Combine(RepoRoot, "Frent.Native.Docs", "Samples");

    // api-reference.md holds generated member signatures, not samples: Frent.Native.Docs/ApiReference rewrites it.
    static IEnumerable<string> Pages() => Directory.GetFiles(Path.Combine(RepoRoot, "docs", "native"), "*.md")
        .Where(p => Path.GetFileName(p) != "api-reference.md");

    [Test]
    public void EveryCodeBlockMatchesItsSample()
    {
        bool update = Environment.GetEnvironmentVariable("FRENT_DOCS_UPDATE") == "1";
        var problems = new List<string>();
        int blocks = 0;
        foreach (string page in Pages())
        {
            string[] lines = File.ReadAllText(page).Replace("\r\n", "\n").Split('\n');
            var output = new List<string>();
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line.StartsWith("```csharp"))
                {
                    string where = $"{Path.GetFileName(page)}:{i + 1}";
                    Match m = output.Count > 0 ? Marker.Match(output[^1]) : Match.Empty;
                    int end = Array.FindIndex(lines, i + 1, l => l.StartsWith("```"));
                    if (end < 0) { problems.Add(where + ": unclosed code block"); break; }
                    string[] body = lines[(i + 1)..end];
                    blocks++;
                    if (!m.Success)
                    {
                        problems.Add(where + ": csharp block without a snippet marker");
                        output.AddRange(lines[i..(end + 1)]);
                    }
                    else
                    {
                        string[] region = Region(m.Groups["file"].Value, m.Groups["region"].Value, where, problems);
                        if (region != null && !update && !region.SequenceEqual(body))
                            problems.Add($"{where}: block differs from {m.Groups["file"].Value}#{m.Groups["region"].Value}");
                        output.Add(line);
                        output.AddRange(update && region != null ? region : body);
                        output.Add(lines[end]);
                    }
                    i = end;
                    continue;
                }
                output.Add(line);
            }
            if (update)
                File.WriteAllText(page, string.Join("\n", output));
        }
        Assert.That(blocks, Is.GreaterThan(0), "no code blocks found");
        Assert.That(problems, Is.Empty, string.Join("\n", problems));
    }

    static string[] Region(string file, string name, string where, List<string> problems)
    {
        string path = Path.GetFullPath(Path.Combine(SamplesDir, file));
        if (!File.Exists(path)) { problems.Add($"{where}: {file} not found"); return null; }
        string[] lines = File.ReadAllText(path).Replace("\r\n", "\n").Split('\n');
        int start = Array.FindIndex(lines, l => l.Trim().TrimStart('/') == "#region " + name);
        if (start < 0) { problems.Add($"{where}: no #region {name} in {file}"); return null; }
        int end = Array.FindIndex(lines, start + 1, l => l.Trim().TrimStart('/').StartsWith("#endregion"));
        string[] body = lines[(start + 1)..end];
        int indent = body.Where(l => l.Trim().Length > 0).Select(l => l.Length - l.TrimStart().Length).DefaultIfEmpty(0).Min();
        return body.Select(l => l.Length >= indent ? l[indent..] : l.TrimStart()).ToArray();
    }
}
