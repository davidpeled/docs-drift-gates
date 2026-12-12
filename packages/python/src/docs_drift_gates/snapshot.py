"""API snapshot files, in the same format as the other packages."""

from __future__ import annotations

import json
from typing import Any

from docs_drift_gates.surface.model import Surface


def to_snapshot(surface: Surface) -> list[dict[str, Any]]:
    """The snapshot of a surface: one entry per declaration, without file positions.

    Args:
        surface: The surface.

    Returns:
        Entries with ``id``, ``kind``, ``signature`` and ``documented``.
    """
    return [
        {"id": d.id, "kind": d.kind, "signature": d.signature, "documented": d.doc is not None}
        for d in surface.declarations
    ]


def serialize_snapshot(entries: list[dict[str, Any]]) -> str:
    """Serialize a snapshot as two-space JSON with a final newline.

    Args:
        entries: The snapshot.

    Returns:
        The file content.
    """
    return json.dumps(entries, indent=2, ensure_ascii=False) + "\n"


def diff_snapshots(expected: list[dict[str, Any]], actual: list[dict[str, Any]]) -> list[str]:
    """The lines that differ between two snapshots.

    Args:
        expected: The committed snapshot.
        actual: The snapshot now.

    Returns:
        ``- old`` and ``+ new`` lines; empty when they agree.
    """

    def key(e: dict[str, Any]) -> str:
        return f"{e['kind']} {e['id']}: {e['signature']}" + ("" if e["documented"] else " (undocumented)")

    before = [key(e) for e in expected]
    after = [key(e) for e in actual]
    return [f"- {k}" for k in before if k not in after] + [f"+ {k}" for k in after if k not in before]
