namespace DocsDriftGates.Gates;

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

/// <summary>A README command to run.</summary>
/// <param name="File">The Markdown file, relative to the root.</param>
/// <param name="Block">The shell block.</param>
/// <param name="Script">The setup blocks of the file, then the block.</param>
/// <param name="Output">The <c>output</c> block right after it, if any.</param>
internal sealed record CommandBlock(string File, CodeBlock Block, string Script, CodeBlock? Output);

/// <summary>DOC002 readme-command-runs: shell blocks tagged <c>test</c> run and print what they should.</summary>
internal static partial class CommandsGate
{
    private static readonly HashSet<string> Shells = new(StringComparer.Ordinal) { "bash", "sh", "shell", "zsh" };

    [GeneratedRegex(@"\x1b\[[0-9;?]*[A-Za-z]")]
    private static partial Regex Ansi();

    /// <summary>Normalizes output: LF line ends, no ANSI colors, no trailing spaces or blank edges.</summary>
    /// <param name="text">Raw output.</param>
    public static string NormalizeOutput(string text)
    {
        var lf = Ansi().Replace(text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n'), "");
        return string.Join("\n", lf.Split('\n').Select(l => l.TrimEnd())).Trim('\n');
    }

    /// <summary>
    /// Whether output matches an <c>output</c> block: exact after normalizing, where a line holding only
    /// <c>...</c> matches any number of lines. With <paramref name="contains"/>, the expected text only has to
    /// appear somewhere in the output: as a substring, or, when it has <c>...</c> lines, as whole lines.
    /// </summary>
    /// <param name="actual">What the command printed.</param>
    /// <param name="expected">The output block.</param>
    /// <param name="contains">Match anywhere in the output instead of the whole output.</param>
    public static bool OutputMatches(string actual, string expected, bool contains)
    {
        var got = NormalizeOutput(actual);
        var want = NormalizeOutput(expected);
        var wantLines = want.Split('\n');
        if (contains)
        {
            if (!wantLines.Any(line => line.Trim() == "..."))
            {
                return got.Contains(want, StringComparison.Ordinal);
            }
            wantLines = ["...", .. wantLines, "..."];
        }
        var gotLines = got.Split('\n');
        bool Match(int i, int j)
        {
            if (i == wantLines.Length)
            {
                return j == gotLines.Length;
            }
            if (wantLines[i].Trim() == "...")
            {
                for (var k = j; k <= gotLines.Length; k++)
                {
                    if (Match(i + 1, k))
                    {
                        return true;
                    }
                }
                return false;
            }
            return j < gotLines.Length && wantLines[i] == gotLines[j] && Match(i + 1, j + 1);
        }
        return Match(0, 0);
    }

    /// <summary>The shell blocks tagged <c>test</c> in the run's Markdown files.</summary>
    /// <param name="ctx">The run's context.</param>
    public static List<CommandBlock> Collect(GateContext ctx)
    {
        var commands = new List<CommandBlock>();
        foreach (var file in ctx.Docs)
        {
            var blocks = ctx.Markdown(file).Blocks;
            var setup = new List<string>();
            for (var i = 0; i < blocks.Count; i++)
            {
                var block = blocks[i];
                if (Markdown.FamilyOf(block.Lang) != "shell")
                {
                    continue;
                }
                if (block.Setup)
                {
                    if (!block.Skip)
                    {
                        setup.Add(block.Code);
                    }
                    continue;
                }
                if (!Shells.Contains(block.Lang) || !block.Flags.Contains("test") || block.Skip)
                {
                    continue;
                }
                var next = i + 1 < blocks.Count ? blocks[i + 1] : null;
                var isOutput = next is { FollowsPrevious: true } && (next.Lang == "output" || next.Flags.Contains("output"));
                commands.Add(new CommandBlock(file, block, string.Join("\n", [.. setup, block.Code]), isOutput ? next : null));
            }
        }
        return commands;
    }

    private static string Tail(string text, int lines = 15)
    {
        var all = NormalizeOutput(text).Split('\n');
        return string.Join("\n", all.Length > lines ? ["...", .. all[^lines..]] : all);
    }

    /// <summary>Runs one command block on the host or in a fresh container.</summary>
    /// <param name="ctx">The run's context.</param>
    /// <param name="command">The block to run.</param>
    /// <param name="container">Docker image to run it in; empty runs it on the host.</param>
    /// <returns>Its finding when it fails, else null.</returns>
    public static Finding? RunOne(GateContext ctx, CommandBlock command, string container)
    {
        var block = command.Block;
        var cwd = block.Attrs.TryGetValue("cwd", out var dir) ? dir : ".";
        var timeout = block.Attrs.TryGetValue("timeout", out var t) ? double.Parse(t, CultureInfo.InvariantCulture) : ctx.Config.CommandsTimeout;
        var expectedExit = block.Attrs.TryGetValue("exit", out var e) ? int.Parse(e, CultureInfo.InvariantCulture) : 0;
        var shell = ctx.Config.CommandsShell;
        Finding Fail(string message) => new(command.File, block.FenceLine, 1, "DOC002", message);

        var info = new ProcessStartInfo(container.Length > 0 ? "docker" : shell)
        {
            WorkingDirectory = container.Length > 0 ? ctx.Root : Path.GetFullPath(Path.Combine(ctx.Root, cwd)),
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        if (container.Length > 0)
        {
            var workdir = "/work/" + cwd.Trim('/');
            foreach (var arg in new[] { "run", "--rm", "-i", "-v", $"{ctx.Root}:/work", "-w", workdir.TrimEnd('/', '.'), container, shell, "-s" })
            {
                info.ArgumentList.Add(arg);
            }
        }
        else
        {
            info.ArgumentList.Add("-s");
        }
        info.Environment["NO_COLOR"] = "1";
        info.Environment["FORCE_COLOR"] = "0";
        Process process;
        try
        {
            process = Process.Start(info)!;
        }
        catch (Win32Exception error)
        {
            return Fail($"cannot run {(container.Length > 0 ? "docker" : shell)}: {error.Message}");
        }
        using (process)
        {
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            process.StandardInput.Write($"set -e\n{command.Script}\n");
            process.StandardInput.Close();
            if (!process.WaitForExit(TimeSpan.FromSeconds(timeout)))
            {
                process.Kill(entireProcessTree: true);
                return Fail($"command did not finish within {timeout.ToString(CultureInfo.InvariantCulture)}s");
            }
            process.WaitForExit();
            var output = stdout.Result + stderr.Result;
            if (process.ExitCode != expectedExit)
            {
                return Fail($"command exited with {process.ExitCode}, expected {expectedExit}. Output:\n{Tail(output)}");
            }
            if (command.Output is { } expected && !OutputMatches(output, expected.Code, expected.Flags.Contains("contains")))
            {
                return Fail($"command output does not match the output block at line {expected.FenceLine}. Got:\n{Tail(output)}");
            }
            return null;
        }
    }

    /// <summary>Runs DOC002.</summary>
    /// <param name="ctx">The run's context.</param>
    /// <param name="container">Docker image overriding <c>commands.container</c>; empty uses the config.</param>
    public static List<Finding> Run(GateContext ctx, string container)
    {
        var image = container.Length > 0 ? container : ctx.Config.CommandsContainer;
        return [.. Collect(ctx).Select(c => RunOne(ctx, c, image)).OfType<Finding>()];
    }
}
