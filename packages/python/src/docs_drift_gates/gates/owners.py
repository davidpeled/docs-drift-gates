"""DOC009 codeowners-coverage: every file has an owner in CODEOWNERS."""

from __future__ import annotations

import re
from dataclasses import dataclass

from docs_drift_gates.context import GateContext
from docs_drift_gates.findings import Finding
from docs_drift_gates.git import list_git_files
from docs_drift_gates.globs import find_files, glob_to_regex

CODEOWNERS_LOCATIONS = (".github/CODEOWNERS", "CODEOWNERS", "docs/CODEOWNERS")
"""Where GitHub looks for a CODEOWNERS file, in order: the first that exists is used."""


@dataclass(frozen=True)
class OwnersEntry:
    """One line of a CODEOWNERS file: a pattern and the owners it names.

    Attributes:
        pattern: The pattern as written.
        owners: The owners; empty when the line takes the files it matches out of ownership.
        line: 1-based line.
    """

    pattern: str
    owners: tuple[str, ...]
    line: int


@dataclass(frozen=True)
class OwnersPattern:
    """A compiled CODEOWNERS pattern.

    Attributes:
        regex: The expression over a relative path.
        dir_only: A trailing ``/``: the pattern matches folders only, so it covers the files inside them.
    """

    regex: re.Pattern[str]
    dir_only: bool


def parse_codeowners(text: str) -> list[OwnersEntry]:
    """Parse a CODEOWNERS file: blank lines and ``#`` comments are skipped.

    A pattern written ``\\#name`` starts with ``#``.

    Args:
        text: The file's content.

    Returns:
        The entries, in file order.
    """
    entries = []
    for i, raw in enumerate(re.split(r"\r?\n", text)):
        line = raw.strip()
        if not line or line.startswith("#"):
            continue
        tokens = line.split()
        pattern = tokens[0][1:] if tokens[0].startswith("\\#") else tokens[0]
        owners: list[str] = []
        for token in tokens[1:]:
            if token.startswith("#"):
                break
            owners.append(token)
        entries.append(OwnersEntry(pattern, tuple(owners), i + 1))
    return entries


def compile_owners_pattern(pattern: str) -> OwnersPattern:
    """Compile a CODEOWNERS pattern with gitignore rules.

    A pattern with a ``/`` (other than a trailing one) is anchored at the root, one without matches at any
    depth; ``*`` and ``?`` stay within a segment, ``**`` crosses them.

    Args:
        pattern: The pattern as written.

    Returns:
        The compiled pattern.
    """
    p = pattern
    dir_only = p.endswith("/")
    if dir_only:
        p = p[:-1]
    anchored = "/" in p
    p = p.removeprefix("/")
    out = []
    i = 0
    while i < len(p):
        char = p[i]
        segment_start = i == 0 or p[i - 1] == "/"
        double = p[i : i + 2] == "**"
        if double and segment_start and p[i + 2 : i + 3] == "/":
            out.append("(?:.*/)?")
            i += 3
            continue
        if double and segment_start and i + 2 == len(p):
            out.append(".*")
            i += 2
            continue
        if char == "*":
            out.append("[^/]*")
            while p[i + 1 : i + 2] == "*":
                i += 1
        elif char == "?":
            out.append("[^/]")
        else:
            out.append(re.escape(char))
        i += 1
    source = "".join(out)
    return OwnersPattern(re.compile(f"^{source}$" if anchored else f"^(?:.*/)?{source}$"), dir_only)


def owners_pattern_matches(compiled: OwnersPattern, file: str) -> bool:
    """Whether a pattern matches a file itself or, as git does, one of the folders it is in.

    Args:
        compiled: The compiled pattern.
        file: Relative, ``/``-separated path.

    Returns:
        True when it matches.
    """
    segments = file.split("/")
    last = len(segments) - 1 if compiled.dir_only else len(segments)
    return any(compiled.regex.match("/".join(segments[:k])) for k in range(1, last + 1))


def run_owners_gate(ctx: GateContext) -> list[Finding]:
    """DOC009 codeowners-coverage: every file has an owner in CODEOWNERS.

    Args:
        ctx: The run's context.

    Returns:
        A finding for each file without an owner, or one for a missing CODEOWNERS file.
    """
    configured = ctx.config.owners_file
    codeowners = configured or next((f for f in CODEOWNERS_LOCATIONS if (ctx.root / f).exists()), "")
    if not codeowners or not (ctx.root / codeowners).exists():
        message = (
            f"the CODEOWNERS file {codeowners} does not exist"
            if codeowners
            else "no CODEOWNERS file; add one at .github/CODEOWNERS, CODEOWNERS or docs/CODEOWNERS"
        )
        return [Finding(codeowners or CODEOWNERS_LOCATIONS[0], 1, 1, "DOC009", message)]
    entries = [(e, compile_owners_pattern(e.pattern)) for e in parse_codeowners(ctx.read(codeowners))]
    excludes = [glob_to_regex(g) for g in ctx.config.owners_exclude]
    files = list_git_files(ctx.root)
    if files is None:
        files = find_files(ctx.root, ["**"])
    findings = []
    for file in files:
        if any(r.match(file) for r in excludes):
            continue
        owner = None
        for entry, compiled in entries:
            if owners_pattern_matches(compiled, file):
                owner = entry
        if owner is not None and owner.owners:
            continue
        message = (
            f'the last CODEOWNERS pattern that matches this file, "{owner.pattern}" on line {owner.line} '
            f"of {codeowners}, names no owner"
            if owner is not None
            else f"no pattern in {codeowners} matches this file; add one with an owner"
        )
        findings.append(Finding(file, 1, 1, "DOC009", message))
    return findings
