"""docs-drift-gates: CI gates that keep Python docs in step with the code.

Markdown code samples compile, tagged README commands run, every public function and class has a
docstring whose parameters match its signature, docs follow signature changes, every version bump
comes with a changelog entry, and, when turned on, every file has an owner in CODEOWNERS.
"""

from docs_drift_gates.config import ConfigError, GatesConfig, load_config
from docs_drift_gates.findings import Finding, format_findings
from docs_drift_gates.rules import RULES, Rule, find_rule
from docs_drift_gates.runner import DEFAULT_GATES, RunResult, extract_surface, run_gates

__all__ = [
    "DEFAULT_GATES",
    "RULES",
    "ConfigError",
    "Finding",
    "GatesConfig",
    "Rule",
    "RunResult",
    "extract_surface",
    "find_rule",
    "format_findings",
    "load_config",
    "run_gates",
]
