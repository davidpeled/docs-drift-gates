#!/usr/bin/env node
import { existsSync, readFileSync, writeFileSync } from "node:fs";
import { createRequire } from "node:module";
import path from "node:path";
import { parseArgs } from "node:util";
import { loadConfig, severityOf } from "./config.js";
import { formatFindings, type OutputFormat } from "./findings.js";
import { DEFAULT_GATES, extractSurface, runGates } from "./index.js";
import { RULES, type GateName } from "./rules.js";
import { diffSnapshots, serializeSnapshot, toSnapshot, type SnapshotEntry } from "./snapshot.js";

const HELP = `Usage: docs-gates <command> [options]

Commands:
  check        Run the samples, api, drift, changelog and owners gates (the default)
  samples      DOC001: TypeScript and JavaScript code blocks in Markdown compile
  commands     DOC002: shell blocks tagged \`test\` run and print what they should (slow)
  api          DOC003, DOC004: exported symbols are documented, @param names match
  drift        DOC005, DOC006: docs follow signature changes, no stale references
  changelog    DOC007, DOC008: a version bump changes the changelog, which lists the version
  owners       DOC009: every file has an owner in CODEOWNERS (off unless the config turns it on)
  surface      Print the public API as JSON; --out writes a snapshot, --check compares with one
  list-rules   List the rules

Options:
  --root <dir>       Folder to check (default: current directory)
  --base <ref>       Compare with this ref, e.g. origin/main (default: $DOCS_GATES_BASE, or
                     origin/$GITHUB_BASE_REF on a GitHub pull request)
  --format <format>  text (default), json or github (workflow annotations)
  --container <img>  commands: run each block in a fresh Docker container of this image
  --out <file>       surface: write the snapshot to this file
  --check <file>     surface: fail when the API differs from this snapshot
  -v, --version      Print the version
  -h, --help         Print this help
`;

const COMMANDS = new Set([
  "check",
  "samples",
  "commands",
  "api",
  "drift",
  "changelog",
  "owners",
  "surface",
  "list-rules",
]);

function main(argv: string[]): number {
  const { values, positionals } = parseArgs({
    args: argv,
    allowPositionals: true,
    options: {
      root: { type: "string" },
      base: { type: "string" },
      format: { type: "string", default: "text" },
      container: { type: "string" },
      out: { type: "string" },
      check: { type: "string" },
      version: { type: "boolean", short: "v" },
      help: { type: "boolean", short: "h" },
    },
  });
  if (values.help) {
    process.stdout.write(HELP);
    return 0;
  }
  if (values.version) {
    const pkg = createRequire(import.meta.url)("../package.json") as { version: string };
    console.log(pkg.version);
    return 0;
  }
  const command = positionals[0] ?? "check";
  if (!COMMANDS.has(command) || positionals.length > 1) {
    process.stderr.write(`docs-gates: unknown command "${positionals.join(" ")}"\n\n${HELP}`);
    return 2;
  }
  const format = values.format as OutputFormat;
  if (!["text", "json", "github"].includes(format)) {
    process.stderr.write(`docs-gates: --format must be text, json or github\n`);
    return 2;
  }
  const root = path.resolve(values.root ?? process.cwd());

  if (command === "list-rules") {
    for (const rule of RULES)
      console.log(
        `${rule.code}  ${rule.name.padEnd(28)} ${rule.gate.padEnd(10)} ${rule.description}`,
      );
    return 0;
  }
  if (command === "surface") {
    const snapshot = toSnapshot(extractSurface(root, loadConfig(root)));
    if (values.check) {
      const file = path.resolve(root, values.check);
      const expected = existsSync(file)
        ? (JSON.parse(readFileSync(file, "utf8")) as SnapshotEntry[])
        : [];
      const diff = diffSnapshots(expected, snapshot);
      if (diff.length > 0) {
        process.stderr.write(
          `docs-gates: the public API differs from ${values.check}:\n${diff.join("\n")}\nRun \`docs-gates surface --out ${values.check}\` and commit it.\n`,
        );
        return 1;
      }
      process.stderr.write(`docs-gates: the public API matches ${values.check}\n`);
      return 0;
    }
    const text = serializeSnapshot(snapshot);
    if (values.out) writeFileSync(path.resolve(root, values.out), text);
    else process.stdout.write(text);
    return 0;
  }

  // An empty value counts as unset: CI sets DOCS_GATES_BASE="" when there is no base commit.
  const base =
    values.base ||
    process.env.DOCS_GATES_BASE ||
    (process.env.GITHUB_BASE_REF ? `origin/${process.env.GITHUB_BASE_REF}` : undefined);
  const gates: readonly GateName[] = command === "check" ? DEFAULT_GATES : [command as GateName];
  const result = runGates({
    root,
    ...(base ? { base } : {}),
    gates,
    ...(values.container ? { container: values.container } : {}),
  });
  if (command === "owners" && severityOf(loadConfig(root), "DOC009") === "off") {
    result.notes.push(
      'DOC009 is off; turn it on with "rules": { "DOC009": "error" } in docs-gates.json',
    );
  }
  if (result.findings.length > 0) console.log(formatFindings(result.findings, format));
  else if (format === "json") console.log("[]");
  for (const note of result.notes) process.stderr.write(`docs-gates: ${note}\n`);
  const warnings = result.findings.length - result.errors;
  process.stderr.write(
    `docs-gates: ${gates.join(", ")}: ${result.errors} error(s), ${warnings} warning(s)\n`,
  );
  return result.errors > 0 ? 1 : 0;
}

try {
  process.exitCode = main(process.argv.slice(2));
} catch (error) {
  process.stderr.write(`docs-gates: ${(error as Error).message}\n`);
  process.exitCode = 2;
}
