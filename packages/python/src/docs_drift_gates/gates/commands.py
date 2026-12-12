"""DOC002 readme-command-runs: shell blocks tagged ``test`` run and print what they should."""

from __future__ import annotations

import os
import posixpath
import re
import subprocess
from dataclasses import dataclass

from docs_drift_gates.context import GateContext
from docs_drift_gates.findings import Finding
from docs_drift_gates.markdown import CodeBlock, family_of

_ANSI = re.compile(r"\x1b\[[0-9;?]*[A-Za-z]")
_SHELLS = {"bash", "sh", "shell", "zsh"}


def normalize_output(text: str) -> str:
    """Normalize command output: LF line ends, no ANSI colors, no trailing spaces or blank edges.

    Args:
        text: Raw output.

    Returns:
        The normalized output.
    """
    text = _ANSI.sub("", text.replace("\r\n", "\n").replace("\r", "\n"))
    return "\n".join(line.rstrip() for line in text.split("\n")).strip("\n")


def output_matches(actual: str, expected: str, contains: bool) -> bool:
    """Whether output matches an ``output`` block.

    Exact after normalizing, where a line holding only ``...`` matches any number of lines. With
    ``contains``, the expected text only has to appear somewhere in the output: as a substring, or, when it
    has ``...`` lines, as whole lines anywhere in the output.

    Args:
        actual: What the command printed.
        expected: The output block.
        contains: Substring matching instead of exact matching.

    Returns:
        True when it matches.
    """
    got = normalize_output(actual)
    want = normalize_output(expected)
    want_lines = want.split("\n")
    if contains:
        if not any(line.strip() == "..." for line in want_lines):
            return want in got
        want_lines = ["...", *want_lines, "..."]
    got_lines = got.split("\n")

    def match(i: int, j: int) -> bool:
        if i == len(want_lines):
            return j == len(got_lines)
        if want_lines[i].strip() == "...":
            return any(match(i + 1, k) for k in range(j, len(got_lines) + 1))
        return j < len(got_lines) and want_lines[i] == got_lines[j] and match(i + 1, j + 1)

    return match(0, 0)


@dataclass
class CommandBlock:
    """A README command to run.

    Attributes:
        file: The Markdown file, relative to the root.
        block: The shell block.
        script: The setup blocks of the file, then the block.
        output: The ``output`` block right after it, if any.
    """

    file: str
    block: CodeBlock
    script: str
    output: CodeBlock | None


def collect_commands(ctx: GateContext) -> list[CommandBlock]:
    """The shell blocks tagged ``test`` in the run's Markdown files.

    Args:
        ctx: The run's context.

    Returns:
        The commands, in file and document order.
    """
    commands = []
    for file in ctx.docs:
        blocks = ctx.markdown(file).blocks
        setup: list[str] = []
        for i, block in enumerate(blocks):
            if family_of(block.lang) != "shell":
                continue
            if block.setup:
                if not block.skip:
                    setup.append(block.code)
                continue
            if block.lang not in _SHELLS or "test" not in block.flags or block.skip:
                continue
            nxt = blocks[i + 1] if i + 1 < len(blocks) else None
            is_output = (
                nxt is not None and nxt.follows_previous and (nxt.lang == "output" or "output" in nxt.flags)
            )
            commands.append(
                CommandBlock(file, block, "\n".join([*setup, block.code]), nxt if is_output else None)
            )
    return commands


def _tail(text: str, lines: int = 15) -> str:
    all_lines = normalize_output(text).split("\n")
    return "\n".join(["...", *all_lines[-lines:]] if len(all_lines) > lines else all_lines)


def run_command(ctx: GateContext, command: CommandBlock, container: str = "") -> Finding | None:
    """Run one command block on the host or in a fresh container.

    Args:
        ctx: The run's context.
        command: The block to run.
        container: Docker image to run it in; empty runs it on the host.

    Returns:
        Its finding when it fails, else None.
    """
    block = command.block
    cwd = block.attrs.get("cwd", ".")
    timeout = float(block.attrs.get("timeout", ctx.config.commands_timeout))
    expected_exit = int(block.attrs.get("exit", "0"))
    shell = ctx.config.commands_shell
    script = f"set -e\n{command.script}\n"
    if container:
        args = ["docker", "run", "--rm", "-i", "-v", f"{ctx.root}:/work"]
        args += ["-w", posixpath.normpath(f"/work/{cwd}"), container, shell, "-s"]
        run_cwd = ctx.root
    else:
        args = [shell, "-s"]
        run_cwd = ctx.root / cwd

    def finding(message: str) -> Finding:
        return Finding(command.file, block.fence_line, 1, "DOC002", message)

    try:
        result = subprocess.run(
            args,
            cwd=run_cwd,
            input=script,
            capture_output=True,
            text=True,
            timeout=timeout,
            env={**os.environ, "NO_COLOR": "1", "FORCE_COLOR": "0"},
            check=False,
        )
    except subprocess.TimeoutExpired:
        return finding(f"command did not finish within {timeout:g}s")
    except OSError as error:
        return finding(f"cannot run {'docker' if container else shell}: {error}")
    output = result.stdout + result.stderr
    if result.returncode != expected_exit:
        return finding(
            f"command exited with {result.returncode}, expected {expected_exit}. Output:\n{_tail(output)}"
        )
    if command.output and not output_matches(output, command.output.code, "contains" in command.output.flags):
        return finding(
            f"command output does not match the output block at line {command.output.fence_line}. "
            f"Got:\n{_tail(output)}"
        )
    return None


def run_commands_gate(ctx: GateContext, container: str = "") -> list[Finding]:
    """DOC002 readme-command-runs.

    Args:
        ctx: The run's context.
        container: Docker image overriding ``commands.container``; empty uses the config.

    Returns:
        The findings.
    """
    image = container or ctx.config.commands_container
    results = [run_command(ctx, command, image) for command in collect_commands(ctx)]
    return [f for f in results if f is not None]
