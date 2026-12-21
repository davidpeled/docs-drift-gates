"""The base side of a comparison: merge base, changed files, files and trees at the base."""

from __future__ import annotations

import io
import subprocess
import tarfile
import tempfile
from collections.abc import Callable
from dataclasses import dataclass
from pathlib import Path
from typing import TypeVar

T = TypeVar("T")


def _git(root: Path, *args: str) -> str:
    return subprocess.run(
        ["git", *args], cwd=root, check=True, capture_output=True, text=True, encoding="utf-8"
    ).stdout


@dataclass
class BaseInfo:
    """The merge base of a ref and HEAD, and what changed since.

    Attributes:
        commit: The merge base commit.
        changed: Files changed between the merge base and the working tree, relative to the root.
        prefix: The root's path inside the repository (empty at the top).
        top: The repository's top folder.
    """

    commit: str
    changed: set[str]
    prefix: str
    top: Path


def resolve_base(root: Path, ref: str) -> BaseInfo:
    """Resolve a ref to its merge base with HEAD and list the files changed since.

    The working tree counts, so uncommitted edits count locally the same way commits do in CI.

    Args:
        root: The folder the gates run in; it can be a sub-folder of the repository.
        ref: A branch, tag or commit, such as ``origin/main``.

    Returns:
        The base.
    """
    try:
        commit = _git(root, "merge-base", ref, "HEAD").strip()
    except subprocess.CalledProcessError as error:
        raise ValueError(
            f'cannot find a merge base of "{ref}" and HEAD (fetch it, or check out with full history)'
        ) from error
    prefix = _git(root, "rev-parse", "--show-prefix").strip()
    top = Path(_git(root, "rev-parse", "--show-toplevel").strip())
    changed: set[str] = set()
    out = _git(root, "diff", "--name-only", "--no-renames", commit)
    out += _git(root, "ls-files", "--others", "--exclude-standard", "--full-name")
    for file in out.splitlines():
        if file and file.startswith(prefix):
            changed.add(file[len(prefix) :])
    return BaseInfo(commit, changed, prefix, top)


def show_at_base(root: Path, base: BaseInfo, file: str) -> str | None:
    """The content of a file at the base.

    Args:
        root: The folder the gates run in.
        base: The base.
        file: Path relative to the root.

    Returns:
        The content, or None when the file did not exist.
    """
    try:
        return _git(root, "show", f"{base.commit}:{base.prefix}{file}")
    except subprocess.CalledProcessError:
        return None


def with_base_tree(base: BaseInfo, use: Callable[[Path], T]) -> T:
    """Write the root's tree at the base to a temporary folder and call ``use`` with it.

    Args:
        base: The base to extract.
        use: Called with the folder that holds the root as it was at the base.

    Returns:
        What ``use`` returns.
    """
    archive = subprocess.run(
        ["git", "archive", "--format=tar", base.commit, base.prefix or "."],
        cwd=base.top,
        check=True,
        capture_output=True,
    ).stdout
    with tempfile.TemporaryDirectory(prefix="docs-gates-base-") as tmp:
        with tarfile.open(fileobj=io.BytesIO(archive)) as tar:
            tar.extractall(tmp, filter="data")
        return use(Path(tmp) / base.prefix if base.prefix else Path(tmp))


def list_git_files(root: Path) -> list[str] | None:
    """The files git sees under a folder: tracked ones and untracked ones it does not ignore.

    Args:
        root: The folder the gates run in.

    Returns:
        The ones that exist as files in the working tree, relative to the root, ``/``-separated and sorted,
        or None when the root is not in a git repository.
    """
    try:
        out = _git(root, "ls-files", "-z", "--cached", "--others", "--exclude-standard")
    except (subprocess.CalledProcessError, OSError):
        return None
    return sorted(f for f in set(out.split("\0")) if f and (root / f).is_file())
