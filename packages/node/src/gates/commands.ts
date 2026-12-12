import { spawnSync } from "node:child_process";
import path from "node:path";
import type { Finding } from "../findings.js";
import { familyOf, type CodeBlock } from "../markdown.js";
import type { GateContext } from "./context.js";

/** Normalizes command output for comparison: LF line ends, no ANSI colors, no trailing spaces or blank edges. */
export function normalizeOutput(text: string): string {
  return (
    text
      .replace(/\r\n?/g, "\n")
      // eslint-disable-next-line no-control-regex
      .replace(/\u001b\[[0-9;?]*[A-Za-z]/g, "")
      .split("\n")
      .map((line) => line.trimEnd())
      .join("\n")
      .replace(/^\n+|\n+$/g, "")
  );
}

/**
 * Whether `actual` output matches the `expected` block. Exact after normalizing, where a line holding only
 * `...` matches any number of lines. With `contains`, `expected` only has to appear somewhere in `actual`: as a
 * substring, or, when it has `...` lines, as whole lines anywhere in the output.
 */
export function outputMatches(actual: string, expected: string, contains: boolean): boolean {
  const got = normalizeOutput(actual);
  const want = normalizeOutput(expected);
  const isGap = (line: string): boolean => line.trim() === "...";
  let wantLines = want.split("\n");
  if (contains) {
    if (!wantLines.some(isGap)) return got.includes(want);
    wantLines = ["...", ...wantLines, "..."];
  }
  const gotLines = got.split("\n");
  const match = (i: number, j: number): boolean => {
    if (i === wantLines.length) return j === gotLines.length;
    if (isGap(wantLines[i]!)) {
      for (let k = j; k <= gotLines.length; k++) if (match(i + 1, k)) return true;
      return false;
    }
    return j < gotLines.length && wantLines[i] === gotLines[j] && match(i + 1, j + 1);
  };
  return match(0, 0);
}

/** A README command to run: a shell block tagged `test`, its setup, and the output block after it, if any. */
export interface CommandBlock {
  /** The Markdown file, relative to the root. */
  file: string;
  /** The shell block. */
  block: CodeBlock;
  /** The script to run: setup blocks of the file, then the block. */
  script: string;
  /** The `output` block right after it, if any. */
  output?: CodeBlock;
}

const SHELLS = new Set(["bash", "sh", "shell", "zsh"]);

/** The shell blocks tagged `test` in the Markdown files of `ctx`. */
export function collectCommands(ctx: GateContext): CommandBlock[] {
  const commands: CommandBlock[] = [];
  for (const file of ctx.docs) {
    const blocks = ctx.markdown(file).blocks;
    const setup: string[] = [];
    blocks.forEach((block, i) => {
      if (familyOf(block.lang) !== "shell") return;
      if (block.setup) {
        if (!block.skip) setup.push(block.code);
        return;
      }
      if (!SHELLS.has(block.lang) || !block.flags.has("test") || block.skip) return;
      const next = blocks[i + 1];
      const isOutput =
        next?.followsPrevious && (next.lang === "output" || next.flags.has("output"));
      commands.push({
        file,
        block,
        script: [...setup, block.code].join("\n"),
        ...(isOutput ? { output: next } : {}),
      });
    });
  }
  return commands;
}

const tail = (text: string, lines = 15): string => {
  const all = normalizeOutput(text).split("\n");
  return (all.length > lines ? ["...", ...all.slice(-lines)] : all).join("\n");
};

/** Runs one command block on the host or in a fresh container and returns its finding, if it fails. */
export function runCommand(
  ctx: GateContext,
  command: CommandBlock,
  container?: string,
): Finding | undefined {
  const { block } = command;
  const cwdAttr = block.attrs.get("cwd") ?? ".";
  const timeout = Number(block.attrs.get("timeout") ?? ctx.config.commands.timeout) * 1000;
  const expectedExit = Number(block.attrs.get("exit") ?? "0");
  const shell = ctx.config.commands.shell;
  const script = `set -e\n${command.script}\n`;
  const result = container
    ? spawnSync(
        "docker",
        [
          "run",
          "--rm",
          "-i",
          "-v",
          `${ctx.root}:/work`,
          "-w",
          path.posix.join("/work", cwdAttr),
          container,
          shell,
          "-s",
        ],
        { input: script, encoding: "utf8", timeout, maxBuffer: 64 * 1024 * 1024 },
      )
    : spawnSync(shell, ["-s"], {
        cwd: path.join(ctx.root, cwdAttr),
        input: script,
        encoding: "utf8",
        timeout,
        maxBuffer: 64 * 1024 * 1024,
        env: { ...process.env, NO_COLOR: "1", FORCE_COLOR: "0" },
      });
  const where = { file: command.file, line: block.fenceLine, column: 1, code: "DOC002" };
  const output = `${result.stdout ?? ""}${result.stderr ?? ""}`;
  if (result.error) {
    const timedOut = (result.error as NodeJS.ErrnoException).code === "ETIMEDOUT";
    return {
      ...where,
      message: timedOut
        ? `command did not finish within ${timeout / 1000}s`
        : `cannot run ${container ? "docker" : shell}: ${result.error.message}`,
    };
  }
  if (result.status !== expectedExit) {
    return {
      ...where,
      message: `command exited with ${result.status ?? result.signal}, expected ${expectedExit}. Output:\n${tail(output)}`,
    };
  }
  if (
    command.output &&
    !outputMatches(output, command.output.code, command.output.flags.has("contains"))
  ) {
    return {
      ...where,
      message: `command output does not match the output block at line ${command.output.fenceLine}. Got:\n${tail(output)}`,
    };
  }
  return undefined;
}

/** DOC002 readme-command-runs. */
export function runCommandsGate(ctx: GateContext, container?: string): Finding[] {
  const image = container ?? ctx.config.commands.container;
  return collectCommands(ctx)
    .map((command) => runCommand(ctx, command, image))
    .filter((finding): finding is Finding => finding !== undefined);
}
