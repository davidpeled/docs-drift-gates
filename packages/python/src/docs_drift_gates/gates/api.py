"""DOC003 public-api-documented and DOC004 doc-params-match."""

from __future__ import annotations

from docs_drift_gates.context import GateContext
from docs_drift_gates.findings import Finding
from docs_drift_gates.surface.model import ApiDeclaration, Surface


def _check_params(decl: ApiDeclaration, require_params: bool) -> list[Finding]:
    if decl.params is None or decl.inherits_doc:
        return []
    if not decl.doc_params and (not require_params or decl.doc is None):
        return []
    findings = []
    named = [p for p in decl.params if p is not None]
    slack = len(decl.params) - len(named)
    documented: set[str] = set()
    for param in decl.doc_params:
        if param.name in documented:
            continue
        documented.add(param.name)
        if param.name in named:
            continue
        if slack > 0:
            slack -= 1
            continue
        findings.append(
            Finding(
                decl.file,
                param.line,
                1,
                "DOC004",
                f"the doc comment of `{decl.id}` documents parameter `{param.name}`, which the signature "
                f"does not have (parameters: {', '.join(named) or 'none'})",
            )
        )
    for name in named:
        if name not in documented:
            findings.append(
                Finding(
                    decl.file,
                    decl.line,
                    decl.column,
                    "DOC004",
                    f"parameter `{name}` of `{decl.id}` is not documented in its doc comment",
                )
            )
    return findings


def check_surface_docs(ctx: GateContext, surface: Surface) -> list[Finding]:
    """DOC003 and DOC004 over a surface.

    Args:
        ctx: The run's context.
        surface: The public API.

    Returns:
        The findings.
    """
    findings = []
    documented_ids = {d.id for d in surface.declarations if d.doc is not None}
    for decl in surface.declarations:
        if decl.requires_doc and decl.doc is None and decl.id not in documented_ids:
            findings.append(
                Finding(
                    decl.file,
                    decl.line,
                    decl.column,
                    "DOC003",
                    f"exported {decl.kind} `{decl.id}` has no doc comment; document it, or make it "
                    "private (a leading `_` or `__all__`) if it is not public API",
                )
            )
        findings.extend(_check_params(decl, ctx.config.require_params))
    return findings
