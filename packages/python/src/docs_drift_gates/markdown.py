"""Markdown parsing: code blocks, skip and setup markers, inline code spans."""

from __future__ import annotations

import re
from dataclasses import dataclass, field


@dataclass
class CodeBlock:
    """A fenced code block, or a hidden setup block written as an HTML comment.

    Attributes:
        lang: First word of the info string, lower-cased; empty when there is none.
        flags: Bare words after the language (``test``, ``skip``, ``setup``, ``contains``).
        attrs: ``key=value`` words after the language (``exit=1``, ``timeout=30``, ``cwd=examples``).
        code: The content, without the fences and the fence's indentation.
        line: 1-based line of the first content line.
        fence_line: 1-based line of the opening fence (or of the ``<!-- setup`` line).
        skip: True for ``<!-- skip -->`` before the block, or a ``skip`` or ``ignore`` flag.
        setup: True for a setup block, prepended to later blocks of its language family.
        hidden: True for a setup block written as an HTML comment.
        follows_previous: True when only blank lines and comments separate it from the previous block.
    """

    lang: str
    flags: set[str]
    attrs: dict[str, str]
    code: str
    line: int
    fence_line: int
    skip: bool = False
    setup: bool = False
    hidden: bool = False
    follows_previous: bool = False


@dataclass
class InlineSpan:
    """An inline code span outside code blocks and HTML comments.

    Attributes:
        text: The span's text, trimmed.
        line: 1-based line.
        column: 1-based column of the opening backtick.
    """

    text: str
    line: int
    column: int


@dataclass
class MarkdownDoc:
    """A parsed Markdown file.

    Attributes:
        blocks: Code blocks and hidden setup blocks, in document order.
        spans: Inline code spans, in document order.
    """

    blocks: list[CodeBlock] = field(default_factory=list)
    spans: list[InlineSpan] = field(default_factory=list)


LANGUAGE_FAMILIES = {
    "ts": "typescript",
    "typescript": "typescript",
    "tsx": "typescript",
    "mts": "typescript",
    "cts": "typescript",
    "js": "javascript",
    "javascript": "javascript",
    "jsx": "javascript",
    "mjs": "javascript",
    "cjs": "javascript",
    "py": "python",
    "python": "python",
    "python3": "python",
    "pycon": "python",
    "cs": "csharp",
    "csharp": "csharp",
    "c#": "csharp",
    "sh": "shell",
    "bash": "shell",
    "shell": "shell",
    "zsh": "shell",
}


def family_of(lang: str) -> str:
    """The family of a block language (``py`` and ``python`` are both ``python``).

    Args:
        lang: The block language.

    Returns:
        The family, or the language itself when it has none.
    """
    return LANGUAGE_FAMILIES.get(lang, lang)


_SKIP = re.compile(r"^<!--\s*(?:docs-gates:\s*)?skip\s*-->$")
_SETUP_START = re.compile(r"^<!--\s*(?:docs-gates:\s*)?setup\s+(\S+)\s*$")
_COMMENT_LINE = re.compile(r"^<!--.*-->$")
_FENCE = re.compile(r"^(\s*)(`{3,}|~{3,})(.*)$")
_INLINE_COMMENT = re.compile(r"<!--.*?-->")


def _parse_info(info: str) -> tuple[str, set[str], dict[str, str]]:
    text = info.strip()
    if text.startswith("{") and text.endswith("}"):
        text = text[1:-1]
    words = [w for w in re.split(r"[\s,]+", text) if w]
    lang = words.pop(0).removeprefix(".").lower() if words else ""
    flags: set[str] = set()
    attrs: dict[str, str] = {}
    for word in words:
        eq = word.find("=")
        if eq > 0:
            value = word[eq + 1 :]
            if len(value) >= 2 and value[0] == value[-1] == '"':
                value = value[1:-1]
            attrs[word[:eq].lower()] = value
        else:
            flags.add(word.lower())
    return lang, flags, attrs


def _scan_spans(text: str, line: int, spans: list[InlineSpan]) -> None:
    i = 0
    while i < len(text):
        if text[i] != "`":
            i += 1
            continue
        n = 0
        while i + n < len(text) and text[i + n] == "`":
            n += 1
        fence = "`" * n
        close = text.find(fence, i + n)
        while close != -1 and close + n < len(text) and text[close + n] == "`":
            skip = close
            while skip < len(text) and text[skip] == "`":
                skip += 1
            close = text.find(fence, skip)
        if close == -1:
            i += n
            continue
        content = text[i + n : close].strip()
        if content:
            spans.append(InlineSpan(content, line, i + 1))
        i = close + n


def parse_markdown(text: str) -> MarkdownDoc:
    """Parse the code blocks, markers and inline code spans of a Markdown document.

    Args:
        text: The document.

    Returns:
        The parsed document.
    """
    lines = text.replace("\r\n", "\n").replace("\r", "\n").split("\n")
    doc = MarkdownDoc()
    pending_skip = False
    clean = False
    in_comment = False
    i = 0
    while i < len(lines):
        raw = lines[i]
        trimmed = raw.strip()
        if in_comment:
            if "-->" in trimmed:
                in_comment = False
            i += 1
            continue
        setup = _SETUP_START.match(trimmed)
        if setup:
            j = i + 1
            body = []
            while j < len(lines) and lines[j].strip() != "-->":
                body.append(lines[j])
                j += 1
            doc.blocks.append(
                CodeBlock(
                    setup.group(1).lower(),
                    {"setup"},
                    {},
                    "\n".join(body),
                    i + 2,
                    i + 1,
                    setup=True,
                    hidden=True,
                    follows_previous=clean,
                )
            )
            i = j + 1
            clean = True
            continue
        if _SKIP.match(trimmed):
            pending_skip = True
            i += 1
            continue
        if _COMMENT_LINE.match(trimmed):
            i += 1
            continue
        if trimmed.startswith("<!--"):
            in_comment = True
            i += 1
            continue
        fence = _FENCE.match(raw)
        if fence and not (fence.group(2)[0] == "`" and "`" in fence.group(3)):
            indent = len(fence.group(1))
            marker = fence.group(2)
            close = re.compile(r"^\s*" + re.escape(marker[0]) + "{" + str(len(marker)) + r",}\s*$")
            body = []
            j = i + 1
            while j < len(lines) and not close.match(lines[j]):
                line = lines[j]
                strip = min(indent, len(line) - len(line.lstrip()))
                body.append(line[strip:])
                j += 1
            lang, flags, attrs = _parse_info(fence.group(3))
            doc.blocks.append(
                CodeBlock(
                    lang,
                    flags,
                    attrs,
                    "\n".join(body),
                    i + 2,
                    i + 1,
                    skip=pending_skip or "skip" in flags or "ignore" in flags,
                    setup="setup" in flags,
                    follows_previous=clean,
                )
            )
            pending_skip = False
            clean = True
            i = j + 1
            continue
        if trimmed:
            clean = False
            pending_skip = False
            _scan_spans(_INLINE_COMMENT.sub(lambda m: " " * len(m.group(0)), raw), i + 1, doc.spans)
        i += 1
    return doc


@dataclass
class Sample:
    """A block to check, with the setup code of its language family that comes before it.

    Attributes:
        block: The block.
        setup: The setup code to prepend, possibly empty.
        setup_lines: How many lines ``setup`` has, to map diagnostics back to the block.
    """

    block: CodeBlock
    setup: str
    setup_lines: int


def samples_of(doc: MarkdownDoc, langs: set[str]) -> list[Sample]:
    """The blocks whose language is one of ``langs``, each with the setup blocks before it.

    Args:
        doc: The parsed document.
        langs: Block languages to return.

    Returns:
        The samples, without skipped blocks and setup blocks themselves.
    """
    setups: dict[str, list[str]] = {}
    samples = []
    for block in doc.blocks:
        family = family_of(block.lang)
        if block.setup:
            if not block.skip:
                setups.setdefault(family, []).append(block.code)
            continue
        if block.skip or block.lang not in langs:
            continue
        parts = setups.get(family, [])
        setup = "\n".join(parts) + "\n" if parts else ""
        samples.append(Sample(block, setup, setup.count("\n")))
    return samples
