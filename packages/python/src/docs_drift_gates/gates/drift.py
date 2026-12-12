"""DOC005 signature-change-documented and DOC006 no-stale-doc-references."""

from __future__ import annotations

import re
from dataclasses import dataclass

from docs_drift_gates.context import GateContext
from docs_drift_gates.findings import Finding
from docs_drift_gates.surface.model import ApiDeclaration, Surface, index_names, stale_reason, to_reference


@dataclass
class _Grouped:
    signature: str
    doc: str
    decl: ApiDeclaration


def _by_id(surface: Surface) -> dict[str, _Grouped]:
    grouped: dict[str, _Grouped] = {}
    for decl in surface.declarations:
        entry = grouped.get(decl.id)
        if entry:
            entry.signature += f"\n{decl.signature}"
            entry.doc += f"\n{decl.doc or ''}"
        else:
            grouped[decl.id] = _Grouped(decl.signature, decl.doc or "", decl)
    return grouped


def _mentions(text: str, name: str) -> bool:
    return re.search(rf"(^|[^\w$]){re.escape(name)}([^\w$]|$)", text, re.MULTILINE) is not None


def check_signature_changes(ctx: GateContext, head: Surface, base: Surface) -> list[Finding]:
    """DOC005: a changed signature needs a changed doc comment or a changed docs page naming it.

    Args:
        ctx: The run's context (it must have a base).
        head: The surface now.
        base: The surface at the base.

    Returns:
        The findings.
    """
    if ctx.base is None:
        return []
    changed_docs = [ctx.read(f) for f in ctx.docs if f in ctx.base.changed]
    before = _by_id(base)
    findings = []
    for dotted, now in _by_id(head).items():
        old = before.get(dotted)
        if old is None or old.signature == now.signature or old.doc != now.doc:
            continue
        name = dotted.rsplit(".", 1)[-1]
        if any(_mentions(text, name) for text in changed_docs):
            continue
        was = old.signature.replace("\n", " | ")
        findings.append(
            Finding(
                now.decl.file,
                now.decl.line,
                now.decl.column,
                "DOC005",
                f"the signature of `{dotted}` changed (was `{was}`) but neither its doc comment nor a docs "
                f"page that mentions `{name}` changed",
            )
        )
    return findings


def check_stale_references(ctx: GateContext, head: Surface, base: Surface | None) -> list[Finding]:
    """DOC006 over the Markdown files' inline code and the doc comments' links.

    Args:
        ctx: The run's context.
        head: The surface now.
        base: The surface at the base, or None.

    Returns:
        The findings.
    """
    head_index = index_names(head)
    base_index = index_names(base) if base is not None else None
    ignored = set(ctx.config.ignore_references)
    findings: list[Finding] = []

    def check(text: str, file: str, line: int, column: int, where: str) -> None:
        reference = to_reference(text)
        if reference is None or reference in ignored:
            return
        reason = stale_reason(reference, head_index, base_index)
        if reason:
            findings.append(Finding(file, line, column, "DOC006", f"{where} references {reason}"))

    if head.declarations or head.containers:
        for file in ctx.docs:
            for span in ctx.markdown(file).spans:
                check(span.text, file, span.line, span.column, "this page")
    for decl in head.declarations:
        for ref in decl.references:
            check(ref.name, decl.file, ref.line, ref.column, f"the doc comment of `{decl.id}`")
    return findings
