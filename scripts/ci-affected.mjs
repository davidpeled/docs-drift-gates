// CI gate: which package jobs a change needs. Run by the `Workspace` job in .github/workflows/ci.yml.
//
//   node scripts/ci-affected.mjs [base]
//
// With a base commit, asks Nx which tasks the change between `base` and HEAD reaches (task inputs, see the
// project.json files and nx.json) and prints one `<project>=true|false` line per package, for $GITHUB_OUTPUT.
// Without a base (manual runs, a new branch, a force push), every job runs.
import { execFileSync } from "node:child_process";
import { appendFileSync, mkdtempSync, readFileSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import path from "node:path";

const PROJECTS = ["node-gates", "python-gates", "dotnet-gates"];
const TARGETS = ["format-check", "lint", "typecheck", "build", "test", "package", "docs"];

const base = process.argv[2];
let affected = null;
if (base) {
  const dir = mkdtempSync(path.join(tmpdir(), "nx-affected-"));
  const file = path.join(dir, "affected.json");
  execFileSync(
    "npx",
    ["nx", "affected", `--base=${base}`, "--head=HEAD", "-t", ...TARGETS, `--explain=${file}`],
    { stdio: ["ignore", "ignore", "inherit"] },
  );
  affected = Object.keys(JSON.parse(readFileSync(file, "utf8")).affected);
  rmSync(dir, { recursive: true, force: true });
}

/** Whether the change reaches a task of `project`. */
const reaches = (project) =>
  affected === null || affected.some((id) => id.startsWith(`${project}:`));

const lines = PROJECTS.map((project) => `${project}=${reaches(project)}`);
console.log(lines.join("\n"));

const summary = process.env.GITHUB_STEP_SUMMARY;
if (summary) {
  const rows = PROJECTS.map(
    (project) => `| ${project} | ${reaches(project) ? "runs" : "skipped"} |`,
  );
  const tasks =
    affected === null ? "every task (no base commit)" : `${affected.length} affected tasks`;
  appendFileSync(
    summary,
    [`### Nx: ${tasks}`, "", "| Project | Checks |", "| --- | --- |", ...rows, ""].join("\n"),
  );
}
