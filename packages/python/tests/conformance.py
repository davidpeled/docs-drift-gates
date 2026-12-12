"""Runs the shared cases in conformance/, as the TypeScript and C# packages do."""

from __future__ import annotations

import json
import os
import shutil
import subprocess
import tempfile
from collections.abc import Callable, Iterator
from contextlib import contextmanager
from dataclasses import dataclass
from pathlib import Path
from typing import Any, TypeVar

CONFORMANCE = Path(__file__).resolve().parents[3] / "conformance"
T = TypeVar("T")


@dataclass
class Case:
    """A conformance case."""

    name: str
    dir: Path
    description: str
    gates: list[str]
    expect: Any
    language: str | None = None

    def expected(self, language: str) -> list[str]:
        """The findings expected from a language, as sorted ``file:line CODE`` strings."""
        expect = self.expect if isinstance(self.expect, list) else self.expect.get(language, [])
        return sorted(expect)


def load_cases(language: str) -> list[Case]:
    """Every case for a language: the shared ones and the ones for that language."""
    cases = []
    for case_file in sorted(CONFORMANCE.glob("*/*/case.json")):
        meta = json.loads(case_file.read_text(encoding="utf-8"))
        if meta.get("language") not in (None, language):
            continue
        name = f"{case_file.parent.parent.name}/{case_file.parent.name}"
        cases.append(
            Case(
                name,
                case_file.parent,
                meta["description"],
                meta["gates"],
                meta["expect"],
                meta.get("language"),
            )
        )
    return cases


_GIT_ENV = {
    **os.environ,
    "GIT_AUTHOR_NAME": "conformance",
    "GIT_AUTHOR_EMAIL": "conformance@example.com",
    "GIT_COMMITTER_NAME": "conformance",
    "GIT_COMMITTER_EMAIL": "conformance@example.com",
}


def _git(cwd: Path, *args: str) -> None:
    subprocess.run(
        ["git", "-c", "commit.gpgsign=false", "-c", "init.defaultBranch=main", *args],
        cwd=cwd,
        env=_GIT_ENV,
        check=True,
        capture_output=True,
    )


@contextmanager
def case_root(case: Case) -> Iterator[tuple[Path, str | None]]:
    """Copy a case to a temporary folder; ``base/`` and ``head/`` become two commits, base ``HEAD~1``."""
    with tempfile.TemporaryDirectory(prefix="docs-gates-case-") as tmp:
        root = Path(tmp)
        if (case.dir / "base").is_dir():
            _git(root, "init", "-q")
            shutil.copytree(case.dir / "base", root, dirs_exist_ok=True, copy_function=shutil.copy)
            _git(root, "add", "-A")
            _git(root, "commit", "-q", "-m", "base")
            for entry in root.iterdir():
                if entry.name != ".git":
                    shutil.rmtree(entry) if entry.is_dir() else entry.unlink()
            shutil.copytree(case.dir / "head", root, dirs_exist_ok=True, copy_function=shutil.copy)
            _git(root, "add", "-A")
            _git(root, "commit", "-q", "-m", "head")
            yield root, "HEAD~1"
        else:
            shutil.copytree(case.dir / "files", root, dirs_exist_ok=True, copy_function=shutil.copy)
            yield root, None


def run_case(case: Case, run: Callable[[Path, str | None], T]) -> T:
    """Run a function over a case's folder."""
    with case_root(case) as (root, base):
        return run(root, base)
