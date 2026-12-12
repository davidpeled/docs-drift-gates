/** A fenced code block, or a hidden setup block written as an HTML comment. */
export interface CodeBlock {
  /** First word of the info string, lower-cased (`ts`, `python`, `bash`). Empty when there is none. */
  lang: string;
  /** Bare words after the language (`test`, `skip`, `setup`, `contains`). */
  flags: Set<string>;
  /** `key=value` words after the language (`exit=1`, `timeout=30`, `cwd=examples`). */
  attrs: Map<string, string>;
  /** The block's content, without the fences and the fence's indentation. */
  code: string;
  /** 1-based line of the first content line. */
  line: number;
  /** 1-based line of the opening fence (or of the `<!-- setup` line). */
  fenceLine: number;
  /** True for `<!-- skip -->` before the block, or a `skip` or `ignore` flag. */
  skip: boolean;
  /** True for a setup block: its code is prepended to later blocks of the same language family. */
  setup: boolean;
  /** True for a setup block written as an HTML comment, which renders as nothing. */
  hidden: boolean;
  /** True when only blank lines and HTML comments separate this block from the previous one. */
  followsPrevious: boolean;
}

/** An inline code span (`` `name` ``) outside code blocks and HTML comments. */
export interface InlineSpan {
  /** The span's text, trimmed. */
  text: string;
  /** 1-based line. */
  line: number;
  /** 1-based column of the opening backtick. */
  column: number;
}

/** A parsed Markdown file. */
export interface MarkdownDoc {
  /** Code blocks and hidden setup blocks, in document order. */
  blocks: CodeBlock[];
  /** Inline code spans, in document order. */
  spans: InlineSpan[];
}

/** Language families: aliases that share setup blocks and are checked by the same compiler. */
export const LANGUAGE_FAMILIES: Readonly<Record<string, string>> = {
  ts: "typescript",
  typescript: "typescript",
  tsx: "typescript",
  mts: "typescript",
  cts: "typescript",
  js: "javascript",
  javascript: "javascript",
  jsx: "javascript",
  mjs: "javascript",
  cjs: "javascript",
  py: "python",
  python: "python",
  python3: "python",
  pycon: "python",
  cs: "csharp",
  csharp: "csharp",
  "c#": "csharp",
  sh: "shell",
  bash: "shell",
  shell: "shell",
  zsh: "shell",
};

/** The family of a block language (`ts` and `tsx` are both `typescript`), or the language itself. */
export const familyOf = (lang: string): string => LANGUAGE_FAMILIES[lang] ?? lang;

const SKIP = /^<!--\s*(?:docs-gates:\s*)?skip\s*-->$/;
const SETUP_START = /^<!--\s*(?:docs-gates:\s*)?setup\s+(\S+)\s*$/;
const COMMENT_LINE = /^<!--.*-->$/;
const FENCE = /^(\s*)(`{3,}|~{3,})(.*)$/;

function parseInfo(info: string): Pick<CodeBlock, "lang" | "flags" | "attrs"> {
  const words = info
    .trim()
    .replace(/^\{(.*)\}$/, "$1")
    .split(/[\s,]+/)
    .filter(Boolean);
  const flags = new Set<string>();
  const attrs = new Map<string, string>();
  const lang = (words.shift() ?? "").replace(/^\./, "").toLowerCase();
  for (const word of words) {
    const eq = word.indexOf("=");
    if (eq > 0)
      attrs.set(word.slice(0, eq).toLowerCase(), word.slice(eq + 1).replace(/^"(.*)"$/, "$1"));
    else flags.add(word.toLowerCase());
  }
  return { lang, flags, attrs };
}

/** Finds the inline code spans of one line of prose. */
function scanSpans(text: string, line: number, spans: InlineSpan[]): void {
  let i = 0;
  while (i < text.length) {
    if (text[i] !== "`") {
      i++;
      continue;
    }
    let n = 0;
    while (text[i + n] === "`") n++;
    const fence = "`".repeat(n);
    let close = text.indexOf(fence, i + n);
    while (close !== -1 && text[close + n] === "`") {
      let skip = close;
      while (text[skip] === "`") skip++;
      close = text.indexOf(fence, skip);
    }
    if (close === -1) {
      i += n;
      continue;
    }
    const content = text.slice(i + n, close).trim();
    if (content) spans.push({ text: content, line, column: i + 1 });
    i = close + n;
  }
}

/** Parses the code blocks, skip and setup markers, and inline code spans of a Markdown document. */
export function parseMarkdown(text: string): MarkdownDoc {
  const lines = text.replace(/\r\n?/g, "\n").split("\n");
  const blocks: CodeBlock[] = [];
  const spans: InlineSpan[] = [];
  let pendingSkip = false;
  let clean = false; // only blank lines and comments since the previous block
  let inComment = false;
  for (let i = 0; i < lines.length; i++) {
    const raw = lines[i]!;
    const trimmed = raw.trim();
    if (inComment) {
      if (trimmed.includes("-->")) inComment = false;
      continue;
    }
    const setup = SETUP_START.exec(trimmed);
    if (setup) {
      const body: string[] = [];
      let j = i + 1;
      while (j < lines.length && lines[j]!.trim() !== "-->") body.push(lines[j++]!);
      blocks.push({
        lang: setup[1]!.toLowerCase(),
        flags: new Set(["setup"]),
        attrs: new Map(),
        code: body.join("\n"),
        line: i + 2,
        fenceLine: i + 1,
        skip: false,
        setup: true,
        hidden: true,
        followsPrevious: clean,
      });
      i = j;
      clean = true;
      continue;
    }
    if (SKIP.test(trimmed)) {
      pendingSkip = true;
      continue;
    }
    if (COMMENT_LINE.test(trimmed)) continue;
    if (trimmed.startsWith("<!--")) {
      inComment = true;
      continue;
    }
    const fence = FENCE.exec(raw);
    if (fence && !(fence[2]![0] === "`" && fence[3]!.includes("`"))) {
      const indent = fence[1]!.length;
      const marker = fence[2]!;
      const close = new RegExp(`^\\s*${marker[0] === "`" ? "`" : "~"}{${marker.length},}\\s*$`);
      const body: string[] = [];
      let j = i + 1;
      while (j < lines.length && !close.test(lines[j]!)) {
        const line = lines[j++]!;
        const strip = Math.min(indent, line.length - line.trimStart().length);
        body.push(line.slice(strip));
      }
      const info = parseInfo(fence[3]!);
      const isSetup = info.flags.has("setup");
      blocks.push({
        ...info,
        code: body.join("\n"),
        line: i + 2,
        fenceLine: i + 1,
        skip: pendingSkip || info.flags.has("skip") || info.flags.has("ignore"),
        setup: isSetup,
        hidden: false,
        followsPrevious: clean,
      });
      pendingSkip = false;
      clean = true;
      i = j;
      continue;
    }
    if (trimmed === "") continue;
    clean = false;
    pendingSkip = false;
    scanSpans(
      raw.replace(/<!--.*?-->/g, (m) => " ".repeat(m.length)),
      i + 1,
      spans,
    );
  }
  return { blocks, spans };
}

/** A block to check, with the setup code of its language family that comes before it. */
export interface Sample {
  /** The block. */
  block: CodeBlock;
  /** The setup code to prepend, possibly empty. */
  setup: string;
  /** How many lines `setup` has, to map diagnostics back to the block. */
  setupLines: number;
}

/**
 * The blocks whose language is one of `langs`, each with the setup blocks of its family before it. Skipped
 * blocks and setup blocks themselves are left out.
 */
export function samplesOf(doc: MarkdownDoc, langs: ReadonlySet<string>): Sample[] {
  const setups = new Map<string, string[]>();
  const samples: Sample[] = [];
  for (const block of doc.blocks) {
    const family = familyOf(block.lang);
    if (block.setup) {
      if (!block.skip) setups.set(family, [...(setups.get(family) ?? []), block.code]);
      continue;
    }
    if (block.skip || !langs.has(block.lang)) continue;
    const parts = setups.get(family) ?? [];
    const setup = parts.length > 0 ? `${parts.join("\n")}\n` : "";
    samples.push({ block, setup, setupLines: setup ? setup.split("\n").length - 1 : 0 });
  }
  return samples;
}
