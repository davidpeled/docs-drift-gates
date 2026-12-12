"""The shared conformance cases."""

from __future__ import annotations

import pytest

from docs_drift_gates import run_gates
from tests.conformance import Case, load_cases, run_case

CASES = load_cases("python")


@pytest.mark.parametrize("case", CASES, ids=[c.name for c in CASES])
def test_conformance(case: Case) -> None:
    result = run_case(case, lambda root, base: run_gates(root, base, case.gates))
    found = sorted(f"{f.file}:{f.line} {f.code}" for f in result.findings)
    details = "\n".join(f"{f.file}:{f.line} {f.code} {f.message}" for f in result.findings)
    assert found == case.expected("python"), details
