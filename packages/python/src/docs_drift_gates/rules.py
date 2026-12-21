"""The rules: stable codes and names shared with the TypeScript and C# packages."""

from __future__ import annotations

from dataclasses import dataclass


@dataclass(frozen=True)
class Rule:
    """One rule: its stable code, its name and the gate that runs it.

    Attributes:
        code: Stable code, ``DOC001`` to ``DOC009``. Codes are never reused.
        name: Kebab-case name, the same in every language.
        gate: The gate that runs the rule.
        needs_base: Whether the rule needs a base commit (``--base``) to compare against.
        description: One line on what the rule checks.
        default_severity: The severity when ``rules`` in the config sets none: ``off`` for opt-in rules.
    """

    code: str
    name: str
    gate: str
    needs_base: bool
    description: str
    default_severity: str = "error"


RULES: tuple[Rule, ...] = (
    Rule(
        "DOC001",
        "code-sample-compiles",
        "samples",
        False,
        "Fenced code samples in Markdown compile or type-check.",
    ),
    Rule(
        "DOC002",
        "readme-command-runs",
        "commands",
        False,
        "Shell blocks tagged `test` exit with the expected code and print the expected output.",
    ),
    Rule(
        "DOC003",
        "public-api-documented",
        "api",
        False,
        "Every exported symbol has a doc comment.",
    ),
    Rule(
        "DOC004",
        "doc-params-match",
        "api",
        False,
        "Parameter names in a doc comment match the signature.",
    ),
    Rule(
        "DOC005",
        "signature-change-documented",
        "drift",
        True,
        "A changed public signature comes with a change to its doc comment or to a docs page.",
    ),
    Rule(
        "DOC006",
        "no-stale-doc-references",
        "drift",
        False,
        "Docs and doc comments do not reference symbols that no longer exist.",
    ),
    Rule(
        "DOC007",
        "version-bump-has-changelog",
        "changelog",
        True,
        "A package whose version changes also changes its changelog.",
    ),
    Rule(
        "DOC008",
        "changelog-has-version",
        "changelog",
        False,
        "A package's changelog has a heading for its current version.",
    ),
    Rule(
        "DOC009",
        "codeowners-coverage",
        "owners",
        False,
        "Every file has an owner in CODEOWNERS (off by default).",
        "off",
    ),
)


def find_rule(code_or_name: str) -> Rule | None:
    """Look up a rule by code (``DOC003``) or name (``public-api-documented``).

    Args:
        code_or_name: The code, in any case, or the kebab-case name.

    Returns:
        The rule, or None when there is no such rule.
    """
    key = code_or_name.strip()
    for rule in RULES:
        if rule.code == key.upper() or rule.name == key:
            return rule
    return None
