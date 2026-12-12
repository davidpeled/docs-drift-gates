"""DOC007 version-bump-has-changelog and DOC008 changelog-has-version."""

from __future__ import annotations

import json
import re
from dataclasses import dataclass
from pathlib import Path, PurePosixPath

from docs_drift_gates.config import PackageConfig
from docs_drift_gates.context import GateContext
from docs_drift_gates.findings import Finding
from docs_drift_gates.git import show_at_base
from docs_drift_gates.globs import find_files


@dataclass
class ManifestVersion:
    """A version read from a manifest.

    Attributes:
        version: The version, such as ``1.2.0``.
        line: 1-based line of the version.
    """

    version: str
    line: int


def _line_of(text: str, index: int) -> int:
    return text.count("\n", 0, index) + 1


def read_manifest_version(file: str, text: str) -> ManifestVersion | None:
    """Read the version of a manifest.

    Understands ``package.json``, ``pyproject.toml`` (``[project]`` or ``[tool.poetry]``), and ``.csproj``
    or ``.props`` files (``<Version>``, ``<VersionPrefix>`` with ``<VersionSuffix>``, ``<PackageVersion>``).

    Args:
        file: The manifest's file name; its extension picks the format.
        text: The manifest's content.

    Returns:
        The version, or None when there is none or it is computed (``$(...)``).
    """
    name = PurePosixPath(file).name.lower()
    if name == "package.json":
        try:
            data = json.loads(text)
        except json.JSONDecodeError:
            return None
        version = data.get("version") if isinstance(data, dict) else None
        if not isinstance(version, str):
            return None
        match = re.search(r'"version"\s*:', text)
        return ManifestVersion(version, _line_of(text, match.start()) if match else 1)
    if name.endswith(".toml"):
        table = ""
        for number, raw in enumerate(text.splitlines(), 1):
            line = raw.strip()
            header = re.match(r"^\[([^\]]+)\]", line)
            if header:
                table = header.group(1).strip()
            elif table in ("project", "tool.poetry"):
                match = re.match(r"""^version\s*=\s*["']([^"']+)["']""", line)
                if match:
                    return ManifestVersion(match.group(1), number)
        return None

    def tag(element: str) -> re.Match[str] | None:
        return re.search(rf"<{element}>\s*([^<]*?)\s*</{element}>", text)

    found = tag("Version") or tag("VersionPrefix") or tag("PackageVersion")
    if not found or "$(" in found.group(1):
        return None
    version = found.group(1)
    suffix = tag("VersionSuffix")
    if not tag("Version") and tag("VersionPrefix") and suffix and "$(" not in suffix.group(1):
        version = f"{version}-{suffix.group(1)}"
    return ManifestVersion(version, _line_of(text, found.start()))


_CHANGELOG_NAMES = ("changelog.md", "changes.md", "history.md")


def find_changelog(root: Path, directory: str) -> str | None:
    """The nearest changelog at or above a folder.

    Args:
        root: The folder the gates run in.
        directory: The folder to start in, relative to the root (empty for the root).

    Returns:
        Its path relative to the root, or None.
    """
    current = directory
    while True:
        absolute = root / current
        if absolute.is_dir():
            for entry in sorted(p.name for p in absolute.iterdir()):
                if entry.lower() in _CHANGELOG_NAMES:
                    return f"{current}/{entry}" if current else entry
        if not current:
            return None
        parent = str(PurePosixPath(current).parent)
        current = "" if parent == "." else parent


def discover_packages(ctx: GateContext) -> list[PackageConfig]:
    """The packages to check: the configured ones, or every manifest with a version.

    Args:
        ctx: The run's context.

    Returns:
        Each package with its changelog resolved (empty when none was found).
    """
    if ctx.config.packages is not None:
        manifests = [p.manifest for p in ctx.config.packages]
    else:
        manifests = [
            f
            for f in find_files(
                ctx.root,
                ["**/package.json", "**/pyproject.toml", "**/*.csproj", "**/Directory.Build.props"],
                ctx.config.exclude,
            )
            if read_manifest_version(f, ctx.read(f)) is not None
        ]
    packages = []
    for i, manifest in enumerate(manifests):
        configured = ctx.config.packages[i].changelog if ctx.config.packages is not None else ""
        directory = str(PurePosixPath(manifest).parent)
        found = find_changelog(ctx.root, "" if directory == "." else directory)
        packages.append(PackageConfig(manifest, configured or found or ""))
    return packages


def _heading_has_version(line: str, version: str) -> bool:
    return re.search(rf"(^|[^\w.])v?{re.escape(version)}(?![\w-]|\.\d)", line) is not None


def run_changelog_gate(ctx: GateContext) -> list[Finding]:
    """DOC007 version-bump-has-changelog and DOC008 changelog-has-version.

    Args:
        ctx: The run's context.

    Returns:
        The findings.
    """
    findings: list[Finding] = []
    for pkg in discover_packages(ctx):
        if not (ctx.root / pkg.manifest).is_file():
            findings.append(
                Finding(pkg.manifest, 1, 1, "DOC007", f"configured manifest {pkg.manifest} does not exist")
            )
            continue
        head = read_manifest_version(pkg.manifest, ctx.read(pkg.manifest))
        if head is None:
            continue
        has_changelog = pkg.changelog != "" and (ctx.root / pkg.changelog).is_file()
        if ctx.base is not None:
            old = show_at_base(ctx.root, ctx.base, pkg.manifest)
            before = read_manifest_version(pkg.manifest, old) if old is not None else None
            if before and before.version != head.version and pkg.changelog not in ctx.base.changed:
                change = f"version changed from {before.version} to {head.version}"
                message = (
                    f"{change} but {pkg.changelog} did not change; add an entry for {head.version}"
                    if has_changelog
                    else f"{change} but the package has no changelog; "
                    f"add a CHANGELOG.md with an entry for {head.version}"
                )
                findings.append(Finding(pkg.manifest, head.line, 1, "DOC007", message))
        if has_changelog:
            lines = ctx.read(pkg.changelog).splitlines()
            if not any(re.match(r"^#{1,6}\s", ln) and _heading_has_version(ln, head.version) for ln in lines):
                findings.append(
                    Finding(
                        pkg.changelog,
                        1,
                        1,
                        "DOC008",
                        f"no heading for version {head.version} of {pkg.manifest}; "
                        f'add one (for example "## {head.version}")',
                    )
                )
    return findings
