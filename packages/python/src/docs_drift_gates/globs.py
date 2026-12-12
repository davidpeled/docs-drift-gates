"""Globs over ``/``-separated relative paths, with the same meaning in every package."""

from __future__ import annotations

import os
import re
from pathlib import Path

SKIPPED_DIRS = frozenset(
    {
        ".git",
        "node_modules",
        "dist",
        "bin",
        "obj",
        ".venv",
        "venv",
        "__pycache__",
        ".nx",
        ".tox",
        ".mypy_cache",
        ".pytest_cache",
        ".ruff_cache",
        "coverage",
    }
)


def glob_to_regex(glob: str) -> re.Pattern[str]:
    """Turn a glob into a regular expression over a whole relative path.

    ``**`` matches any number of path segments (zero included), ``*`` anything within a segment and
    ``?`` one character.

    Args:
        glob: The glob, such as ``docs/**/*.md``.

    Returns:
        The compiled expression.
    """
    pattern = glob.removeprefix("./")
    out = []
    i = 0
    while i < len(pattern):
        char = pattern[i]
        if char == "*":
            if pattern[i + 1 : i + 2] == "*":
                if pattern[i + 2 : i + 3] == "/":
                    out.append("(?:.*/)?")
                    i += 3
                else:
                    out.append(".*")
                    i += 2
                continue
            out.append("[^/]*")
        elif char == "?":
            out.append("[^/]")
        else:
            out.append(re.escape(char))
        i += 1
    return re.compile("^" + "".join(out) + "$")


def matches_any(file: str, globs: list[str]) -> bool:
    """Whether a relative path matches any of the globs.

    Args:
        file: Relative, ``/``-separated path.
        globs: The globs to try.

    Returns:
        True when one matches.
    """
    return any(glob_to_regex(g).match(file) for g in globs)


def find_files(root: Path, include: list[str], exclude: list[str] | None = None) -> list[str]:
    """List the files under a folder that match the include globs and none of the exclude globs.

    Args:
        root: The folder to walk; dependency and build folders are skipped.
        include: Globs a file must match.
        exclude: Globs a file must not match.

    Returns:
        Relative, ``/``-separated, sorted paths.
    """
    includes = [glob_to_regex(g) for g in include]
    excludes = [glob_to_regex(g) for g in exclude or []]
    found = []
    for directory, dirs, files in os.walk(root):
        dirs[:] = [d for d in dirs if d not in SKIPPED_DIRS]
        rel_dir = Path(directory).relative_to(root).as_posix()
        for name in files:
            rel = name if rel_dir == "." else f"{rel_dir}/{name}"
            if any(r.match(rel) for r in includes) and not any(r.match(rel) for r in excludes):
                found.append(rel)
    return sorted(found)
