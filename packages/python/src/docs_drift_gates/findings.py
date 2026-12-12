"""Findings and their output formats."""

from __future__ import annotations

import json
from dataclasses import asdict, dataclass

from docs_drift_gates.rules import find_rule


@dataclass
class Finding:
    """One problem a gate found. Paths are relative to the root, with ``/`` separators.

    Attributes:
        file: The file the problem is in.
        line: 1-based line.
        column: 1-based column.
        code: Rule code, such as ``DOC003``.
        message: What is wrong and, where it helps, how to fix it.
        severity: ``error`` or ``warn``, set when the findings are resolved against the config.
    """

    file: str
    line: int
    column: int
    code: str
    message: str
    severity: str = "error"


def sort_findings(findings: list[Finding]) -> list[Finding]:
    """Sort findings by file, line, column and code, the same order as the other packages.

    Args:
        findings: The findings to sort.

    Returns:
        A new, sorted list.
    """
    return sorted(findings, key=lambda f: (f.file, f.line, f.column, f.code))


def _rule_name(code: str) -> str:
    rule = find_rule(code)
    return rule.name if rule else ""


def format_findings(findings: list[Finding], output_format: str) -> str:
    """Format findings as ``text``, ``json`` or ``github`` (workflow annotations).

    Args:
        findings: The findings to format.
        output_format: ``text``, ``json`` or ``github``.

    Returns:
        The formatted findings, one per line for text and github.
    """
    if output_format == "json":
        return json.dumps([{**asdict(f), "rule": _rule_name(f.code) or f.code} for f in findings], indent=2)
    lines = []
    for f in findings:
        severity = "warning" if f.severity == "warn" else "error"
        if output_format == "github":
            message = f.message.replace("%", "%25").replace("\r", "%0D").replace("\n", "%0A")
            lines.append(
                f"::{severity} file={f.file},line={f.line},col={f.column},"
                f"title={f.code} {_rule_name(f.code)}::{message}"
            )
        else:
            lines.append(
                f"{f.file}:{f.line}:{f.column}: {severity} {f.code} {_rule_name(f.code)}: {f.message}"
            )
    return "\n".join(lines)
