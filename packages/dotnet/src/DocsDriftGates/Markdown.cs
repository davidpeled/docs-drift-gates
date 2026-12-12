namespace DocsDriftGates;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

/// <summary>A fenced code block, or a hidden setup block written as an HTML comment.</summary>
internal sealed class CodeBlock
{
    /// <summary>First word of the info string, lower-cased; empty when there is none.</summary>
    public required string Lang { get; init; }

    /// <summary>Bare words after the language (<c>test</c>, <c>skip</c>, <c>setup</c>, <c>contains</c>).</summary>
    public required HashSet<string> Flags { get; init; }

    /// <summary><c>key=value</c> words after the language (<c>exit=1</c>, <c>timeout=30</c>, <c>cwd=examples</c>).</summary>
    public required Dictionary<string, string> Attrs { get; init; }

    /// <summary>The content, without the fences and the fence's indentation.</summary>
    public required string Code { get; init; }

    /// <summary>1-based line of the first content line.</summary>
    public required int Line { get; init; }

    /// <summary>1-based line of the opening fence (or of the <c>&lt;!-- setup</c> line).</summary>
    public required int FenceLine { get; init; }

    /// <summary>True for <c>&lt;!-- skip --&gt;</c> before the block, or a <c>skip</c> or <c>ignore</c> flag.</summary>
    public bool Skip { get; init; }

    /// <summary>True for a setup block, prepended to later blocks of its language family.</summary>
    public bool Setup { get; init; }

    /// <summary>True for a setup block written as an HTML comment.</summary>
    public bool Hidden { get; init; }

    /// <summary>True when only blank lines and comments separate it from the previous block.</summary>
    public bool FollowsPrevious { get; init; }
}

/// <summary>An inline code span outside code blocks and HTML comments.</summary>
/// <param name="Text">The span's text, trimmed.</param>
/// <param name="Line">1-based line.</param>
/// <param name="Column">1-based column of the opening backtick.</param>
internal sealed record InlineSpan(string Text, int Line, int Column);

/// <summary>A parsed Markdown file.</summary>
/// <param name="Blocks">Code blocks and hidden setup blocks, in document order.</param>
/// <param name="Spans">Inline code spans, in document order.</param>
internal sealed record MarkdownDoc(List<CodeBlock> Blocks, List<InlineSpan> Spans);

/// <summary>A block to check, with the setup code of its language family before it.</summary>
/// <param name="Block">The block.</param>
/// <param name="SetupCode">The setup code to prepend, possibly empty.</param>
/// <param name="SetupLines">How many lines the setup code has.</param>
internal sealed record Sample(CodeBlock Block, string SetupCode, int SetupLines);

/// <summary>Markdown parsing with the same rules as the npm and PyPI packages.</summary>
internal static partial class Markdown
{
    private static readonly Dictionary<string, string> Families = new(StringComparer.Ordinal)
    {
        ["ts"] = "typescript",
        ["typescript"] = "typescript",
        ["tsx"] = "typescript",
        ["mts"] = "typescript",
        ["cts"] = "typescript",
        ["js"] = "javascript",
        ["javascript"] = "javascript",
        ["jsx"] = "javascript",
        ["mjs"] = "javascript",
        ["cjs"] = "javascript",
        ["py"] = "python",
        ["python"] = "python",
        ["python3"] = "python",
        ["pycon"] = "python",
        ["cs"] = "csharp",
        ["csharp"] = "csharp",
        ["c#"] = "csharp",
        ["sh"] = "shell",
        ["bash"] = "shell",
        ["shell"] = "shell",
        ["zsh"] = "shell",
    };

    /// <summary>The family of a block language (<c>cs</c> and <c>csharp</c> are both <c>csharp</c>).</summary>
    /// <param name="lang">The block language.</param>
    public static string FamilyOf(string lang) => Families.TryGetValue(lang, out var family) ? family : lang;

    [GeneratedRegex(@"^<!--\s*(?:docs-gates:\s*)?skip\s*-->$")]
    private static partial Regex SkipMarker();

    [GeneratedRegex(@"^<!--\s*(?:docs-gates:\s*)?setup\s+(\S+)\s*$")]
    private static partial Regex SetupStart();

    [GeneratedRegex(@"^<!--.*-->$")]
    private static partial Regex CommentLine();

    [GeneratedRegex(@"^(\s*)(`{3,}|~{3,})(.*)$")]
    private static partial Regex Fence();

    [GeneratedRegex(@"<!--.*?-->")]
    private static partial Regex InlineComment();

    [GeneratedRegex(@"[\s,]+")]
    private static partial Regex WordSeparator();

    private static (string Lang, HashSet<string> Flags, Dictionary<string, string> Attrs) ParseInfo(string info)
    {
        var text = info.Trim();
        if (text.StartsWith('{') && text.EndsWith('}'))
        {
            text = text[1..^1];
        }
        var words = WordSeparator().Split(text).Where(w => w.Length > 0).ToList();
        var lang = words.Count > 0 ? words[0].TrimStart('.').ToLowerInvariant() : "";
        var flags = new HashSet<string>(StringComparer.Ordinal);
        var attrs = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var word in words.Skip(1))
        {
            var eq = word.IndexOf('=', StringComparison.Ordinal);
            if (eq > 0)
            {
                var value = word[(eq + 1)..];
                if (value.Length >= 2 && value[0] == '"' && value[^1] == '"')
                {
                    value = value[1..^1];
                }
                attrs[word[..eq].ToLowerInvariant()] = value;
            }
            else
            {
                flags.Add(word.ToLowerInvariant());
            }
        }
        return (lang, flags, attrs);
    }

    private static void ScanSpans(string text, int line, List<InlineSpan> spans)
    {
        var i = 0;
        while (i < text.Length)
        {
            if (text[i] != '`')
            {
                i++;
                continue;
            }
            var n = 0;
            while (i + n < text.Length && text[i + n] == '`')
            {
                n++;
            }
            var fence = new string('`', n);
            var close = text.IndexOf(fence, i + n, StringComparison.Ordinal);
            while (close != -1 && close + n < text.Length && text[close + n] == '`')
            {
                var skip = close;
                while (skip < text.Length && text[skip] == '`')
                {
                    skip++;
                }
                close = text.IndexOf(fence, skip, StringComparison.Ordinal);
            }
            if (close == -1)
            {
                i += n;
                continue;
            }
            var content = text[(i + n)..close].Trim();
            if (content.Length > 0)
            {
                spans.Add(new InlineSpan(content, line, i + 1));
            }
            i = close + n;
        }
    }

    /// <summary>Parses the code blocks, markers and inline code spans of a Markdown document.</summary>
    /// <param name="text">The document.</param>
    public static MarkdownDoc Parse(string text)
    {
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        var blocks = new List<CodeBlock>();
        var spans = new List<InlineSpan>();
        var pendingSkip = false;
        var clean = false;
        var inComment = false;
        for (var i = 0; i < lines.Length; i++)
        {
            var raw = lines[i];
            var trimmed = raw.Trim();
            if (inComment)
            {
                if (trimmed.Contains("-->", StringComparison.Ordinal))
                {
                    inComment = false;
                }
                continue;
            }
            var setup = SetupStart().Match(trimmed);
            if (setup.Success)
            {
                var body = new List<string>();
                var j = i + 1;
                while (j < lines.Length && lines[j].Trim() != "-->")
                {
                    body.Add(lines[j++]);
                }
                blocks.Add(new CodeBlock
                {
                    Lang = setup.Groups[1].Value.ToLowerInvariant(),
                    Flags = ["setup"],
                    Attrs = [],
                    Code = string.Join("\n", body),
                    Line = i + 2,
                    FenceLine = i + 1,
                    Setup = true,
                    Hidden = true,
                    FollowsPrevious = clean,
                });
                i = j;
                clean = true;
                continue;
            }
            if (SkipMarker().IsMatch(trimmed))
            {
                pendingSkip = true;
                continue;
            }
            if (CommentLine().IsMatch(trimmed))
            {
                continue;
            }
            if (trimmed.StartsWith("<!--", StringComparison.Ordinal))
            {
                inComment = true;
                continue;
            }
            var fence = Fence().Match(raw);
            if (fence.Success && !(fence.Groups[2].Value[0] == '`' && fence.Groups[3].Value.Contains('`', StringComparison.Ordinal)))
            {
                var indent = fence.Groups[1].Value.Length;
                var marker = fence.Groups[2].Value;
                var close = new Regex($@"^\s*{Regex.Escape(marker[0].ToString())}{{{marker.Length},}}\s*$");
                var body = new List<string>();
                var j = i + 1;
                while (j < lines.Length && !close.IsMatch(lines[j]))
                {
                    var line = lines[j++];
                    var strip = Math.Min(indent, line.Length - line.TrimStart().Length);
                    body.Add(line[strip..]);
                }
                var (lang, flags, attrs) = ParseInfo(fence.Groups[3].Value);
                blocks.Add(new CodeBlock
                {
                    Lang = lang,
                    Flags = flags,
                    Attrs = attrs,
                    Code = string.Join("\n", body),
                    Line = i + 2,
                    FenceLine = i + 1,
                    Skip = pendingSkip || flags.Contains("skip") || flags.Contains("ignore"),
                    Setup = flags.Contains("setup"),
                    FollowsPrevious = clean,
                });
                pendingSkip = false;
                clean = true;
                i = j;
                continue;
            }
            if (trimmed.Length == 0)
            {
                continue;
            }
            clean = false;
            pendingSkip = false;
            ScanSpans(InlineComment().Replace(raw, m => new string(' ', m.Length)), i + 1, spans);
        }
        return new MarkdownDoc(blocks, spans);
    }

    /// <summary>The blocks whose language is one of <paramref name="langs"/>, each with its setup code.</summary>
    /// <param name="doc">The parsed document.</param>
    /// <param name="langs">Block languages to return.</param>
    public static List<Sample> SamplesOf(MarkdownDoc doc, IReadOnlySet<string> langs)
    {
        var setups = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var samples = new List<Sample>();
        foreach (var block in doc.Blocks)
        {
            var family = FamilyOf(block.Lang);
            if (block.Setup)
            {
                if (!block.Skip)
                {
                    if (!setups.TryGetValue(family, out var list))
                    {
                        setups[family] = list = [];
                    }
                    list.Add(block.Code);
                }
                continue;
            }
            if (block.Skip || !langs.Contains(block.Lang))
            {
                continue;
            }
            var parts = setups.TryGetValue(family, out var found) ? found : [];
            var setupCode = parts.Count > 0 ? string.Join("\n", parts) + "\n" : "";
            samples.Add(new Sample(block, setupCode, setupCode.Count(c => c == '\n')));
        }
        return samples;
    }
}
