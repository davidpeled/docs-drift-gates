namespace DocsDriftGates;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Formats.Tar;
using System.IO;
using System.Linq;

/// <summary>The merge base of a ref and HEAD, and what changed since.</summary>
/// <param name="Commit">The merge base commit.</param>
/// <param name="Changed">Files changed since, working tree included, relative to the root.</param>
/// <param name="Prefix">The root's path inside the repository (empty at the top).</param>
/// <param name="Top">The repository's top folder.</param>
internal sealed record BaseInfo(string Commit, HashSet<string> Changed, string Prefix, string Top);

/// <summary>The git calls the gates make.</summary>
internal static class Git
{
    private static (int Code, string Out, byte[] Bytes) Run(string cwd, bool binary, params string[] args)
    {
        var info = new ProcessStartInfo("git")
        {
            WorkingDirectory = cwd,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var arg in args)
        {
            info.ArgumentList.Add(arg);
        }
        using var process = Process.Start(info)!;
        string text = "";
        byte[] bytes = [];
        var stderr = process.StandardError.ReadToEndAsync();
        if (binary)
        {
            using var memory = new MemoryStream();
            process.StandardOutput.BaseStream.CopyTo(memory);
            bytes = memory.ToArray();
        }
        else
        {
            text = process.StandardOutput.ReadToEnd();
        }
        process.WaitForExit();
        _ = stderr.Result;
        return (process.ExitCode, text, bytes);
    }

    private static string Text(string cwd, params string[] args)
    {
        var (code, output, _) = Run(cwd, false, args);
        return code == 0 ? output : throw new InvalidOperationException($"git {string.Join(' ', args)} failed");
    }

    /// <summary>Resolves a ref to its merge base with HEAD and lists the files changed since.</summary>
    /// <param name="root">The folder the gates run in.</param>
    /// <param name="reference">A branch, tag or commit, such as <c>origin/main</c>.</param>
    public static BaseInfo ResolveBase(string root, string reference)
    {
        var (code, output, _) = Run(root, false, "merge-base", reference, "HEAD");
        if (code != 0)
        {
            throw new ConfigException($"cannot find a merge base of \"{reference}\" and HEAD (fetch it, or check out with full history)");
        }
        var commit = output.Trim();
        var prefix = Text(root, "rev-parse", "--show-prefix").Trim();
        var top = Text(root, "rev-parse", "--show-toplevel").Trim();
        var changed = new HashSet<string>(StringComparer.Ordinal);
        var all = Text(root, "diff", "--name-only", "--no-renames", commit)
            + Text(root, "ls-files", "--others", "--exclude-standard", "--full-name");
        foreach (var file in all.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            if (file.StartsWith(prefix, StringComparison.Ordinal))
            {
                changed.Add(file[prefix.Length..]);
            }
        }
        return new BaseInfo(commit, changed, prefix, top);
    }

    /// <summary>The content of a file at the base, or null when it did not exist.</summary>
    /// <param name="root">The folder the gates run in.</param>
    /// <param name="baseInfo">The base.</param>
    /// <param name="file">Path relative to the root.</param>
    public static string? ShowAtBase(string root, BaseInfo baseInfo, string file)
    {
        var (code, output, _) = Run(root, false, "show", $"{baseInfo.Commit}:{baseInfo.Prefix}{file}");
        return code == 0 ? output : null;
    }

    /// <summary>Writes the root's tree at the base to a temporary folder and calls <paramref name="use"/> with it.</summary>
    /// <typeparam name="T">What <paramref name="use"/> returns.</typeparam>
    /// <param name="baseInfo">The base to extract.</param>
    /// <param name="use">Called with the folder that holds the root as it was at the base.</param>
    public static T WithBaseTree<T>(BaseInfo baseInfo, Func<string, T> use)
    {
        var dir = Directory.CreateTempSubdirectory("docs-gates-base-").FullName;
        try
        {
            var (_, _, tar) = Run(baseInfo.Top, true, "archive", "--format=tar", baseInfo.Commit, baseInfo.Prefix.Length > 0 ? baseInfo.Prefix : ".");
            using (var stream = new MemoryStream(tar))
            {
                TarFile.ExtractToDirectory(stream, dir, overwriteFiles: true);
            }
            return use(baseInfo.Prefix.Length > 0 ? Path.Combine(dir, baseInfo.Prefix) : dir);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    /// <summary>
    /// The files git sees under a folder: tracked ones and untracked ones it does not ignore, that exist as files
    /// in the working tree (relative to the root, <c>/</c>-separated, sorted). Null when the root is not in a git
    /// repository.
    /// </summary>
    /// <param name="root">The folder the gates run in.</param>
    public static List<string>? ListFiles(string root)
    {
        int code;
        string output;
        try
        {
            (code, output, _) = Run(root, false, "ls-files", "-z", "--cached", "--others", "--exclude-standard");
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null;
        }
        if (code != 0)
        {
            return null;
        }
        var files = new HashSet<string>(output.Split('\0', StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal)
            .Where(file => File.Exists(Path.Combine(root, file)))
            .ToList();
        files.Sort(StringComparer.Ordinal);
        return files;
    }
}
