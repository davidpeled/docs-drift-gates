"""The ``docs-gates`` command."""

from __future__ import annotations

import argparse
import json
import os
import sys
from importlib.metadata import PackageNotFoundError, version
from pathlib import Path

from docs_drift_gates.config import load_config
from docs_drift_gates.findings import format_findings
from docs_drift_gates.rules import RULES
from docs_drift_gates.runner import DEFAULT_GATES, extract_surface, run_gates
from docs_drift_gates.snapshot import diff_snapshots, serialize_snapshot, to_snapshot

COMMANDS = {
    "check": "Run the samples, api, drift, changelog and owners gates (the default)",
    "samples": "DOC001: Python code blocks in Markdown compile",
    "commands": "DOC002: shell blocks tagged `test` run and print what they should (slow)",
    "api": "DOC003, DOC004: public symbols have docstrings whose parameters match",
    "drift": "DOC005, DOC006: docs follow signature changes, no stale references",
    "changelog": "DOC007, DOC008: a version bump changes the changelog, which lists the version",
    "owners": "DOC009: every file has an owner in CODEOWNERS (off unless the config turns it on)",
    "surface": "Print the public API as JSON; --out writes a snapshot, --check compares with one",
    "list-rules": "List the rules",
}


def _version() -> str:
    try:
        return version("docs-drift-gates")
    except PackageNotFoundError:  # pragma: no cover - running from a source checkout
        return "0.0.0"


def _parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(
        prog="docs-gates",
        description="CI gates that keep docs in step with the code.",
        epilog="Commands:\n" + "\n".join(f"  {k:<11} {v}" for k, v in COMMANDS.items()),
        formatter_class=argparse.RawDescriptionHelpFormatter,
    )
    parser.add_argument("command", nargs="?", default="check", choices=list(COMMANDS), metavar="command")
    parser.add_argument("--root", default=".", help="folder to check (default: current directory)")
    parser.add_argument(
        "--base",
        help="compare with this ref, e.g. origin/main (default: $DOCS_GATES_BASE, or "
        "origin/$GITHUB_BASE_REF on a GitHub pull request)",
    )
    parser.add_argument("--format", default="text", choices=["text", "json", "github"])
    parser.add_argument("--container", default="", help="commands: run each block in this Docker image")
    parser.add_argument("--out", help="surface: write the snapshot to this file")
    parser.add_argument("--check", help="surface: fail when the API differs from this snapshot")
    parser.add_argument("-v", "--version", action="version", version=_version())
    return parser


def _surface(root: Path, out: str | None, check: str | None) -> int:
    snapshot = to_snapshot(extract_surface(root, load_config(root)))
    if check:
        file = root / check
        expected = json.loads(file.read_text(encoding="utf-8")) if file.is_file() else []
        diff = diff_snapshots(expected, snapshot)
        if diff:
            print(f"docs-gates: the public API differs from {check}:", file=sys.stderr)
            print("\n".join(diff), file=sys.stderr)
            print(f"Run `docs-gates surface --out {check}` and commit it.", file=sys.stderr)
            return 1
        print(f"docs-gates: the public API matches {check}", file=sys.stderr)
        return 0
    text = serialize_snapshot(snapshot)
    if out:
        (root / out).write_text(text, encoding="utf-8")
    else:
        sys.stdout.write(text)
    return 0


def main(argv: list[str] | None = None) -> int:
    """Run the CLI.

    Args:
        argv: Arguments without the program name; ``sys.argv[1:]`` when None.

    Returns:
        The exit code: 0 when no error was found, 1 when one was, 2 for a usage or config problem.
    """
    args = _parser().parse_args(argv)
    root = Path(args.root).resolve()
    try:
        if args.command == "list-rules":
            for rule in RULES:
                print(f"{rule.code}  {rule.name:<28} {rule.gate:<10} {rule.description}")
            return 0
        if args.command == "surface":
            return _surface(root, args.out, args.check)
        base = args.base or os.environ.get("DOCS_GATES_BASE")
        if not base and os.environ.get("GITHUB_BASE_REF"):
            base = f"origin/{os.environ['GITHUB_BASE_REF']}"
        gates = DEFAULT_GATES if args.command == "check" else (args.command,)
        result = run_gates(root, base, gates, args.container)
        if args.command == "owners" and load_config(root).severity("DOC009") == "off":
            result.notes.append(
                'DOC009 is off; turn it on with "rules": { "DOC009": "error" } in docs-gates.json'
            )
    except Exception as error:
        print(f"docs-gates: {error}", file=sys.stderr)
        return 2
    if result.findings:
        print(format_findings(result.findings, args.format))
    elif args.format == "json":
        print("[]")
    for note in result.notes:
        print(f"docs-gates: {note}", file=sys.stderr)
    warnings = len(result.findings) - result.errors
    print(f"docs-gates: {', '.join(gates)}: {result.errors} error(s), {warnings} warning(s)", file=sys.stderr)
    return 1 if result.errors else 0


if __name__ == "__main__":  # pragma: no cover
    sys.exit(main())
