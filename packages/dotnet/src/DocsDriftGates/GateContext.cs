namespace DocsDriftGates;

using System.Collections.Generic;
using System.IO;

/// <summary>The root, the config, the base (when given) and the Markdown files of a run.</summary>
internal sealed class GateContext
{
    private readonly Dictionary<string, MarkdownDoc> parsed = [];

    /// <summary>Builds the context of a run.</summary>
    /// <param name="root">The folder the gates run in.</param>
    /// <param name="config">The resolved config.</param>
    /// <param name="baseInfo">The base, or null.</param>
    public GateContext(string root, GatesConfig config, BaseInfo? baseInfo)
    {
        Root = root;
        Config = config;
        Base = baseInfo;
        Docs = Globs.FindFiles(root, config.Docs, config.Exclude);
    }

    /// <summary>Absolute path of the folder the gates run in.</summary>
    public string Root { get; }

    /// <summary>The resolved config.</summary>
    public GatesConfig Config { get; }

    /// <summary>The base to compare with, or null.</summary>
    public BaseInfo? Base { get; }

    /// <summary>Markdown files the gates read, relative to the root.</summary>
    public List<string> Docs { get; }

    /// <summary>Reads a file relative to the root.</summary>
    /// <param name="file">Relative path.</param>
    public string Read(string file) => File.ReadAllText(Path.Combine(Root, file));

    /// <summary>Parses a Markdown file relative to the root, cached.</summary>
    /// <param name="file">Relative path.</param>
    public MarkdownDoc Markdown(string file)
    {
        if (!parsed.TryGetValue(file, out var doc))
        {
            parsed[file] = doc = DocsDriftGates.Markdown.Parse(Read(file));
        }
        return doc;
    }
}
