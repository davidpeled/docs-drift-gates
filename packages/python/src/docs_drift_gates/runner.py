"""Run the gates."""

from __future__ import annotations

from dataclasses import dataclass, field
from pathlib import Path

from docs_drift_gates.config import GatesConfig, load_config
from docs_drift_gates.context import GateContext
from docs_drift_gates.findings import Finding, sort_findings
from docs_drift_gates.gates.api import check_surface_docs
from docs_drift_gates.gates.changelog import run_changelog_gate
from docs_drift_gates.gates.commands import run_commands_gate
from docs_drift_gates.gates.drift import check_signature_changes, check_stale_references
from docs_drift_gates.gates.owners import run_owners_gate
from docs_drift_gates.gates.samples import run_samples_gate
from docs_drift_gates.git import resolve_base, with_base_tree
from docs_drift_gates.rules import RULES
from docs_drift_gates.surface.model import Surface, exclude_ids
from docs_drift_gates.surface.python import extract_python_surface

DEFAULT_GATES = ("samples", "api", "drift", "changelog", "owners")
"""The gates ``docs-gates check`` runs: all but ``commands``, which is slow and runs on its own.

``owners`` runs only when DOC009 is turned on in the config."""


@dataclass
class RunResult:
    """What a run found.

    Attributes:
        findings: Every finding that is not turned off, sorted, each with its severity.
        notes: Notes about checks that did not run, such as rules that need a base.
    """

    findings: list[Finding] = field(default_factory=list)
    notes: list[str] = field(default_factory=list)

    @property
    def errors(self) -> int:
        """How many findings are errors. A run passes when this is 0."""
        return sum(1 for f in self.findings if f.severity == "error")


def extract_surface(root: Path, config: GatesConfig | None = None) -> Surface:
    """Extract the Python public API of a project, as the API and drift gates see it.

    Args:
        root: The project folder.
        config: The config; read from ``root`` when None.

    Returns:
        The surface, without ``api.exclude`` ids.
    """
    config = config or load_config(root)
    return exclude_ids(extract_python_surface(root, config), config.api_exclude)


def run_gates(
    root: Path | str = ".",
    base: str | None = None,
    gates: tuple[str, ...] | list[str] = DEFAULT_GATES,
    container: str = "",
    config: GatesConfig | None = None,
) -> RunResult:
    """Run the gates and return their findings.

    Args:
        root: The folder to check.
        base: A ref to compare with, such as ``origin/main``; DOC005, DOC007 and part of DOC006 need it.
        gates: The gates to run.
        container: Docker image for the ``commands`` gate, overriding ``commands.container``.
        config: A config to use instead of reading ``docs-gates.json``.

    Returns:
        The findings, sorted, with their severities.
    """
    root = Path(root).resolve()
    config = config or load_config(root)
    selected = set(gates)
    # Only drift and changelog compare with the base: the other gates run without its history.
    uses_base = "drift" in selected or "changelog" in selected
    base_info = resolve_base(root, base) if base and uses_base else None
    ctx = GateContext.create(root, config, base_info)
    findings: list[Finding] = []
    head: list[Surface] = []

    def head_surface() -> Surface:
        if not head:
            head.append(extract_surface(root, config))
        return head[0]

    if "samples" in selected:
        findings += run_samples_gate(ctx)
    if "commands" in selected:
        findings += run_commands_gate(ctx, container)
    if "api" in selected:
        findings += check_surface_docs(ctx, head_surface())
    if "drift" in selected:
        base_surface = with_base_tree(base_info, lambda d: extract_surface(d, config)) if base_info else None
        if base_surface is not None:
            findings += check_signature_changes(ctx, head_surface(), base_surface)
        findings += check_stale_references(ctx, head_surface(), base_surface)
    if "changelog" in selected:
        findings += run_changelog_gate(ctx)
    if "owners" in selected and config.severity("DOC009") != "off":
        findings += run_owners_gate(ctx)
    result = RunResult()
    if base_info is None:
        need = [r.code for r in RULES if r.needs_base and r.gate in selected]
        if need:
            result.notes.append(f"{' and '.join(need)} need --base <ref>; skipped")
    for finding in findings:
        finding.severity = config.severity(finding.code)
    result.findings = sort_findings([f for f in findings if f.severity != "off"])
    return result
