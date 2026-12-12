"""DOC001 code-sample-compiles for Python blocks."""

from __future__ import annotations

import ast
import os
import re
import subprocess
import sys
import tempfile
from dataclasses import dataclass
from pathlib import Path

from docs_drift_gates.config import ConfigError
from docs_drift_gates.context import GateContext
from docs_drift_gates.findings import Finding
from docs_drift_gates.markdown import Sample, samples_of

SAMPLE_LANGUAGES = {"python", "py", "python3", "pycon"}
MYPY_ARGS = [sys.executable, "-m", "mypy", "--no-error-summary", "--show-column-numbers", "--no-pretty"]
MYPY_ARGS += ["--hide-error-context", "--no-color-output", "--show-absolute-path"]
_MYPY_LINE = re.compile(r"^(.*?):(\d+):(?:(\d+):)? error: (.*)$")


def pycon_to_source(code: str) -> str:
    """Turn an interactive session (``>>>`` prompts) into a script, keeping line numbers.

    Args:
        code: The ``pycon`` block.

    Returns:
        The code lines without prompts; output lines become blank lines.
    """
    lines = []
    for line in code.split("\n"):
        if line.startswith((">>> ", "... ")):
            lines.append(line[4:])
        elif line.rstrip() in (">>>", "..."):
            lines.append("")
        else:
            lines.append("")
    return "\n".join(lines)


@dataclass
class _Prepared:
    file: str
    sample: Sample
    source: str

    def where(self, line: int, column: int) -> tuple[int, int, str]:
        in_block = line - 1 - self.sample.setup_lines
        if in_block < 0:
            return self.sample.block.line, 1, " (in its setup)"
        return self.sample.block.line + in_block, column, ""


def _prepare(ctx: GateContext) -> list[_Prepared]:
    prepared = []
    for file in ctx.docs:
        for sample in samples_of(ctx.markdown(file), SAMPLE_LANGUAGES):
            code = sample.block.code
            if sample.block.lang == "pycon":
                code = pycon_to_source(code)
            prepared.append(_Prepared(file, sample, f"{sample.setup}{code}\n"))
    return prepared


def _finding(item: _Prepared, line: int, column: int, message: str) -> Finding:
    at_line, at_column, suffix = item.where(line, column)
    return Finding(
        item.file,
        at_line,
        at_column,
        "DOC001",
        f"{item.sample.block.lang} sample does not compile{suffix}: {message}",
    )


def _compile(item: _Prepared) -> Finding | None:
    try:
        compile(item.source, item.file, "exec", flags=ast.PyCF_ALLOW_TOP_LEVEL_AWAIT, dont_inherit=True)
    except SyntaxError as error:
        return _finding(item, error.lineno or 1, error.offset or 1, f"SyntaxError: {error.msg}")
    return None


def _env(ctx: GateContext) -> dict[str, str]:
    paths = [str((ctx.root / r).resolve()) for r in ctx.config.python_roots]
    existing = os.environ.get("PYTHONPATH")
    # No colored tracebacks (Python 3.13+ colors them under FORCE_COLOR, which CI runners often set).
    return {
        **os.environ,
        "PYTHONPATH": os.pathsep.join([*paths, *([existing] if existing else [])]),
        "NO_COLOR": "1",
        "PYTHON_COLORS": "0",
    }


def _mypy(ctx: GateContext, items: list[_Prepared]) -> list[Finding]:
    try:
        import mypy  # noqa: F401  # pyright: ignore[reportUnusedImport]
    except ImportError as error:
        raise ConfigError('"python.samples" is "mypy" but mypy is not installed') from error
    findings = []
    with tempfile.TemporaryDirectory(prefix="docs-gates-samples-") as tmp:
        by_path: dict[str, _Prepared] = {}
        for index, item in enumerate(items):
            path = Path(tmp) / f"docs_gates_sample_{index}.py"
            path.write_text(item.source, encoding="utf-8")
            by_path[str(path)] = item
        env = _env(ctx)
        env["MYPYPATH"] = env["PYTHONPATH"]
        result = subprocess.run(
            [*MYPY_ARGS, *by_path],
            cwd=ctx.root,
            capture_output=True,
            text=True,
            env=env,
            check=False,
        )
        for line in result.stdout.splitlines():
            match = _MYPY_LINE.match(line)
            if match and match.group(1) in by_path:
                item = by_path[match.group(1)]
                findings.append(
                    _finding(item, int(match.group(2)), int(match.group(3) or 1), f"mypy: {match.group(4)}")
                )
    return findings


def _run(ctx: GateContext, item: _Prepared) -> Finding | None:
    with tempfile.TemporaryDirectory(prefix="docs-gates-run-") as tmp:
        path = Path(tmp) / "sample.py"
        path.write_text(item.source, encoding="utf-8")
        try:
            result = subprocess.run(
                [sys.executable, str(path)],
                cwd=ctx.root,
                capture_output=True,
                text=True,
                env=_env(ctx),
                timeout=ctx.config.commands_timeout,
                check=False,
            )
        except subprocess.TimeoutExpired:
            return _finding(item, 1, 1, f"did not finish within {ctx.config.commands_timeout:g}s")
        if result.returncode == 0:
            return None
        lines = [
            int(m.group(1)) for m in re.finditer(rf'File "{re.escape(str(path))}", line (\d+)', result.stderr)
        ]
        last = (
            result.stderr.strip().splitlines()[-1] if result.stderr.strip() else f"exit {result.returncode}"
        )
        return _finding(item, lines[-1] if lines else item.sample.setup_lines + 1, 1, last)


def run_samples_gate(ctx: GateContext) -> list[Finding]:
    """DOC001 for ``python``, ``py``, ``python3`` and ``pycon`` blocks.

    ``python.samples`` picks the check: ``compile`` (syntax, the default), ``mypy`` (type-check with the
    project's mypy config) or ``run`` (execute each block and require exit code 0).

    Args:
        ctx: The run's context.

    Returns:
        The findings.
    """
    items = _prepare(ctx)
    findings = []
    compiled = []
    for item in items:
        problem = _compile(item)
        if problem:
            findings.append(problem)
        else:
            compiled.append(item)
    if compiled and ctx.config.python_samples == "mypy":
        findings.extend(_mypy(ctx, compiled))
    elif ctx.config.python_samples == "run":
        findings.extend(f for f in (_run(ctx, item) for item in compiled) if f is not None)
    return findings
