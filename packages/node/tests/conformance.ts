// Runs the shared cases in conformance/ (see conformance/README.md). The Python and C# packages run the same
// cases, so the three implementations report the same findings for the same input.
import { execFileSync } from "node:child_process";
import { cpSync, existsSync, mkdtempSync, readdirSync, readFileSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import path from "node:path";

export const CONFORMANCE = path.resolve(import.meta.dirname, "../../../conformance");

/** A conformance case, as `case.json` describes it. */
export interface ConformanceCase {
  name: string;
  dir: string;
  description: string;
  language?: string;
  gates: string[];
  expect: string[] | Record<string, string[]>;
}

/** Every case for `language`: the shared ones and the ones for that language. */
export function loadCases(language: string): ConformanceCase[] {
  const cases: ConformanceCase[] = [];
  for (const gate of readdirSync(CONFORMANCE, { withFileTypes: true })) {
    if (!gate.isDirectory()) continue;
    for (const entry of readdirSync(path.join(CONFORMANCE, gate.name), { withFileTypes: true })) {
      const dir = path.join(CONFORMANCE, gate.name, entry.name);
      if (!entry.isDirectory() || !existsSync(path.join(dir, "case.json"))) continue;
      const meta = JSON.parse(readFileSync(path.join(dir, "case.json"), "utf8")) as Omit<
        ConformanceCase,
        "name" | "dir"
      >;
      if (meta.language && meta.language !== language) continue;
      cases.push({ ...meta, name: `${gate.name}/${entry.name}`, dir });
    }
  }
  return cases;
}

/** The findings a case expects from `language`, as sorted `file:line CODE` strings. */
export function expected(testCase: ConformanceCase, language: string): string[] {
  const expect = Array.isArray(testCase.expect)
    ? testCase.expect
    : (testCase.expect[language] ?? []);
  return [...expect].sort();
}

const GIT_ENV = {
  ...process.env,
  GIT_AUTHOR_NAME: "conformance",
  GIT_AUTHOR_EMAIL: "conformance@example.com",
  GIT_COMMITTER_NAME: "conformance",
  GIT_COMMITTER_EMAIL: "conformance@example.com",
};

const git = (cwd: string, ...args: string[]): void => {
  execFileSync("git", ["-c", "commit.gpgsign=false", "-c", "init.defaultBranch=main", ...args], {
    cwd,
    env: GIT_ENV,
    stdio: "ignore",
  });
};

/**
 * Copies a case into a temporary folder and calls `run`. A case with `base/` and `head/` becomes a git
 * repository with two commits, and `run` gets `HEAD~1` as the base.
 */
export function withCase<T>(testCase: ConformanceCase, run: (root: string, base?: string) => T): T {
  const root = mkdtempSync(path.join(tmpdir(), "docs-gates-case-"));
  try {
    const baseDir = path.join(testCase.dir, "base");
    if (existsSync(baseDir)) {
      git(root, "init", "-q");
      cpSync(baseDir, root, { recursive: true });
      git(root, "add", "-A");
      git(root, "commit", "-q", "-m", "base");
      for (const entry of readdirSync(root)) {
        if (entry !== ".git") rmSync(path.join(root, entry), { recursive: true, force: true });
      }
      cpSync(path.join(testCase.dir, "head"), root, { recursive: true });
      git(root, "add", "-A");
      git(root, "commit", "-q", "-m", "head");
      return run(root, "HEAD~1");
    }
    cpSync(path.join(testCase.dir, "files"), root, { recursive: true });
    return run(root);
  } finally {
    rmSync(root, { recursive: true, force: true });
  }
}
