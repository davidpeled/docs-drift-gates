"""``docs-gates.json`` (or ``[tool.docs-gates]`` in ``pyproject.toml``), shared with the other packages."""

from __future__ import annotations

import json
import tomllib
from dataclasses import dataclass, field
from pathlib import Path
from typing import Any

from docs_drift_gates.rules import find_rule

CONFIG_FILE = "docs-gates.json"


class ConfigError(Exception):
    """A config the gates cannot use; the CLI exits with code 2."""


@dataclass
class PackageConfig:
    """A package whose version and changelog the changelog gate compares.

    Attributes:
        manifest: The manifest holding the version.
        changelog: The changelog; empty means the nearest one at or above the manifest's folder.
    """

    manifest: str
    changelog: str = ""


@dataclass
class GatesConfig:
    """The resolved config. Every key of the file is optional; see the defaults below.

    Attributes:
        docs: Markdown files the gates read.
        exclude: Files no gate reads.
        rules: Severity per rule code: ``error``, ``warn`` or ``off``.
        commands_timeout: Seconds a README command block may run.
        commands_shell: Shell that runs each block.
        commands_container: Docker image to run each block in, or empty to run on the host.
        require_params: Require every parameter to be documented, even when a docstring documents none.
        api_exclude: Symbol ids (globs over dotted names) the API and drift gates skip.
        ignore_references: Names never reported as stale references.
        owners_file: The CODEOWNERS file, or empty for the first of ``.github/CODEOWNERS``, ``CODEOWNERS``
            and ``docs/CODEOWNERS``.
        owners_exclude: Files (globs) that need no owner in CODEOWNERS.
        packages: Packages for the changelog gate; None discovers every versioned manifest.
        python_roots: Folders that hold the importable packages.
        python_samples: How Python samples are checked: ``compile``, ``mypy`` or ``run``.
    """

    docs: list[str] = field(default_factory=lambda: ["**/*.md"])
    exclude: list[str] = field(default_factory=lambda: ["**/CHANGELOG.md"])
    rules: dict[str, str] = field(default_factory=dict)
    commands_timeout: float = 120
    commands_shell: str = "bash"
    commands_container: str = ""
    require_params: bool = False
    api_exclude: list[str] = field(default_factory=list)
    ignore_references: list[str] = field(default_factory=list)
    owners_file: str = ""
    owners_exclude: list[str] = field(default_factory=list)
    packages: list[PackageConfig] | None = None
    python_roots: list[str] = field(default_factory=list)
    python_samples: str = "compile"

    def severity(self, code: str) -> str:
        """The severity findings of a rule get.

        Args:
            code: The rule code.

        Returns:
            ``error``, ``warn`` or ``off``.
        """
        rule = find_rule(code)
        return self.rules.get(code, rule.default_severity if rule else "error")


def _section(raw: dict[str, Any], key: str) -> dict[str, Any]:
    value = raw.get(key, {})
    if not isinstance(value, dict):
        raise ConfigError(f'{CONFIG_FILE}: "{key}" must be an object')
    return value


def _strings(value: Any, key: str, fallback: list[str]) -> list[str]:
    if value is None:
        return fallback
    if not isinstance(value, list) or not all(isinstance(v, str) for v in value):
        raise ConfigError(f'{CONFIG_FILE}: "{key}" must be an array of strings')
    return list(value)


def resolve_config(raw: dict[str, Any], root: Path) -> GatesConfig:
    """Fill in the defaults of a parsed config and check its types.

    Args:
        raw: The parsed file.
        root: The folder the gates run in, for defaults that depend on what exists.

    Returns:
        The resolved config.
    """
    rules: dict[str, str] = {}
    for key, value in _section(raw, "rules").items():
        rule = find_rule(key)
        if rule is None:
            raise ConfigError(f'{CONFIG_FILE}: unknown rule "{key}" in "rules"')
        if value not in ("error", "warn", "off"):
            raise ConfigError(f'{CONFIG_FILE}: rule "{key}" must be "error", "warn" or "off"')
        rules[rule.code] = value
    commands = _section(raw, "commands")
    api = _section(raw, "api")
    drift = _section(raw, "drift")
    owners = _section(raw, "owners")
    python = _section(raw, "python")
    timeout = commands.get("timeout", 120)
    if not isinstance(timeout, int | float) or isinstance(timeout, bool) or timeout <= 0:
        raise ConfigError(f'{CONFIG_FILE}: "commands.timeout" must be a positive number of seconds')
    packages = None
    if "packages" in raw:
        if not isinstance(raw["packages"], list):
            raise ConfigError(f'{CONFIG_FILE}: "packages" must be an array')
        packages = []
        for entry in raw["packages"]:
            if not isinstance(entry, dict) or not isinstance(entry.get("manifest"), str):
                raise ConfigError(f'{CONFIG_FILE}: each "packages" entry needs a "manifest" string')
            changelog = entry.get("changelog")
            packages.append(PackageConfig(entry["manifest"], changelog if isinstance(changelog, str) else ""))
    samples = python.get("samples", "compile")
    if samples not in ("compile", "mypy", "run"):
        raise ConfigError(f'{CONFIG_FILE}: "python.samples" must be "compile", "mypy" or "run"')
    default_roots = ["src"] if (root / "src").is_dir() else ["."]
    return GatesConfig(
        docs=_strings(raw.get("docs"), "docs", ["**/*.md"]),
        exclude=_strings(raw.get("exclude"), "exclude", ["**/CHANGELOG.md"]),
        rules=rules,
        commands_timeout=float(timeout),
        commands_shell=str(commands.get("shell", "bash")),
        commands_container=str(commands.get("container", "")),
        require_params=api.get("requireParams") is True,
        api_exclude=_strings(api.get("exclude"), "api.exclude", []),
        ignore_references=_strings(drift.get("ignoreReferences"), "drift.ignoreReferences", []),
        owners_file=str(owners.get("file", "")),
        owners_exclude=_strings(owners.get("exclude"), "owners.exclude", []),
        packages=packages,
        python_roots=_strings(python.get("roots"), "python.roots", default_roots),
        python_samples=samples,
    )


def load_config(root: Path) -> GatesConfig:
    """Read ``docs-gates.json`` from a folder, or ``[tool.docs-gates]`` from its ``pyproject.toml``.

    Args:
        root: The folder the gates run in; paths in the config are relative to it.

    Returns:
        The config with every default filled in.
    """
    raw: Any = {}
    file = root / CONFIG_FILE
    pyproject = root / "pyproject.toml"
    if file.is_file():
        try:
            raw = json.loads(file.read_text(encoding="utf-8"))
        except json.JSONDecodeError as error:
            raise ConfigError(f"{CONFIG_FILE}: {error}") from error
    elif pyproject.is_file():
        try:
            raw = tomllib.loads(pyproject.read_text(encoding="utf-8")).get("tool", {}).get("docs-gates", {})
        except tomllib.TOMLDecodeError:
            raw = {}
    if not isinstance(raw, dict):
        raise ConfigError(f"{CONFIG_FILE} must hold a JSON object")
    return resolve_config(raw, root)
