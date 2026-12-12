namespace DocsDriftGates.Tests;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;

/// <summary>Runs the shared cases in conformance/, as the npm and PyPI packages do.</summary>
internal static class Conformance
{
    public static readonly string Root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../../../conformance"));

    public sealed record Case(string Name, string Dir, string Description, string[] Gates, List<string> Expected);

    public static IEnumerable<Case> Load(string language)
    {
        foreach (var file in Directory.EnumerateFiles(Root, "case.json", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            var meta = doc.RootElement;
            if (meta.TryGetProperty("language", out var lang) && lang.GetString() != language)
            {
                continue;
            }
            var dir = Path.GetDirectoryName(file)!;
            var expect = meta.GetProperty("expect");
            var list = expect.ValueKind == JsonValueKind.Array
                ? expect.EnumerateArray().Select(e => e.GetString()!).ToList()
                : expect.TryGetProperty(language, out var own) ? own.EnumerateArray().Select(e => e.GetString()!).ToList() : [];
            list.Sort(StringComparer.Ordinal);
            yield return new Case(
                Path.GetRelativePath(Root, dir).Replace('\\', '/'),
                dir,
                meta.GetProperty("description").GetString()!,
                [.. meta.GetProperty("gates").EnumerateArray().Select(g => g.GetString()!)],
                list);
        }
    }

    private static readonly string[] GitConfig =
        ["-c", "commit.gpgsign=false", "-c", "init.defaultBranch=main", "-c", "user.name=conformance", "-c", "user.email=conformance@example.com"];

    private static void Git(string cwd, params string[] args)
    {
        var info = new ProcessStartInfo("git") { WorkingDirectory = cwd, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var arg in GitConfig.Concat(args))
        {
            info.ArgumentList.Add(arg);
        }
        using var process = Process.Start(info)!;
        process.StandardOutput.ReadToEnd();
        process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"git {string.Join(' ', args)} failed");
        }
    }

    private static void Copy(string from, string to)
    {
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
            File.SetLastWriteTimeUtc(target, DateTime.UtcNow);
        }
    }

    /// <summary>Copies a case to a temporary folder; base/ and head/ become two commits, base HEAD~1.</summary>
    public static T With<T>(Case testCase, Func<string, string?, T> run)
    {
        var root = Directory.CreateTempSubdirectory("docs-gates-case-").FullName;
        try
        {
            var baseDir = Path.Combine(testCase.Dir, "base");
            if (!Directory.Exists(baseDir))
            {
                Copy(Path.Combine(testCase.Dir, "files"), root);
                return run(root, null);
            }
            Git(root, "init", "-q");
            Copy(baseDir, root);
            Git(root, "add", "-A");
            Git(root, "commit", "-q", "-m", "base");
            foreach (var entry in new DirectoryInfo(root).EnumerateFileSystemInfos().Where(e => e.Name != ".git"))
            {
                if (entry is DirectoryInfo d)
                {
                    d.Delete(recursive: true);
                }
                else
                {
                    entry.Delete();
                }
            }
            Copy(Path.Combine(testCase.Dir, "head"), root);
            Git(root, "add", "-A");
            Git(root, "commit", "-q", "-m", "head");
            return run(root, "HEAD~1");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
