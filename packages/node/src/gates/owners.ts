import { existsSync } from "node:fs";
import path from "node:path";
import type { Finding } from "../findings.js";
import { listGitFiles } from "../git.js";
import { escapeRegExp, findFiles, globToRegExp } from "../glob.js";
import type { GateContext } from "./context.js";

/** Where GitHub looks for a CODEOWNERS file, in order: the first that exists is used. */
export const CODEOWNERS_LOCATIONS: readonly string[] = [
  ".github/CODEOWNERS",
  "CODEOWNERS",
  "docs/CODEOWNERS",
];

/** One line of a CODEOWNERS file: a pattern and the owners it names. */
export interface OwnersEntry {
  /** The pattern as written. */
  pattern: string;
  /** The owners: users, teams or emails. Empty when the line takes the files it matches out of ownership. */
  owners: string[];
  /** 1-based line. */
  line: number;
}

/** Parses a CODEOWNERS file: blank lines and `#` comments are skipped, `\#` starts a pattern with `#`. */
export function parseCodeowners(text: string): OwnersEntry[] {
  const entries: OwnersEntry[] = [];
  text.split(/\r?\n/).forEach((raw, i) => {
    const line = raw.trim();
    if (line === "" || line.startsWith("#")) return;
    const tokens = line.split(/\s+/);
    const first = tokens[0]!;
    const pattern = first.startsWith("\\#") ? first.slice(1) : first;
    const owners: string[] = [];
    for (const token of tokens.slice(1)) {
      if (token.startsWith("#")) break;
      owners.push(token);
    }
    entries.push({ pattern, owners, line: i + 1 });
  });
  return entries;
}

/** A compiled CODEOWNERS pattern. */
interface CompiledPattern {
  regex: RegExp;
  /** A trailing `/`: the pattern matches folders only, so it covers the files inside them. */
  dirOnly: boolean;
}

/**
 * Compiles a CODEOWNERS pattern with gitignore rules: a pattern with a `/` (other than a trailing one) is
 * anchored at the root, one without matches at any depth; `*` and `?` stay within a segment, `**` crosses them.
 */
export function compileOwnersPattern(pattern: string): CompiledPattern {
  let p = pattern;
  const dirOnly = p.endsWith("/");
  if (dirOnly) p = p.slice(0, -1);
  const anchored = p.includes("/");
  if (p.startsWith("/")) p = p.slice(1);
  let source = "";
  for (let i = 0; i < p.length; i++) {
    const char = p[i]!;
    const segmentStart = i === 0 || p[i - 1] === "/";
    if (char === "*" && p[i + 1] === "*" && segmentStart && p[i + 2] === "/") {
      source += "(?:.*/)?";
      i += 2;
    } else if (char === "*" && p[i + 1] === "*" && segmentStart && i + 2 === p.length) {
      source += ".*";
      i += 1;
    } else if (char === "*") {
      source += "[^/]*";
      while (p[i + 1] === "*") i++;
    } else if (char === "?") {
      source += "[^/]";
    } else {
      source += escapeRegExp(char);
    }
  }
  return { regex: new RegExp(anchored ? `^${source}$` : `^(?:.*/)?${source}$`), dirOnly };
}

/** Whether a pattern matches `file` itself or, as git does, one of the folders it is in. */
export function ownersPatternMatches(compiled: CompiledPattern, file: string): boolean {
  const segments = file.split("/");
  const last = compiled.dirOnly ? segments.length - 1 : segments.length;
  for (let k = 1; k <= last; k++) {
    if (compiled.regex.test(segments.slice(0, k).join("/"))) return true;
  }
  return false;
}

/** DOC009 codeowners-coverage: every file has an owner in CODEOWNERS. */
export function runOwnersGate(ctx: GateContext): Finding[] {
  const configured = ctx.config.owners.file;
  const codeowners =
    configured ?? CODEOWNERS_LOCATIONS.find((file) => existsSync(path.join(ctx.root, file)));
  if (codeowners === undefined || !existsSync(path.join(ctx.root, codeowners))) {
    return [
      {
        file: codeowners ?? CODEOWNERS_LOCATIONS[0]!,
        line: 1,
        column: 1,
        code: "DOC009",
        message:
          codeowners === undefined
            ? "no CODEOWNERS file; add one at .github/CODEOWNERS, CODEOWNERS or docs/CODEOWNERS"
            : `the CODEOWNERS file ${codeowners} does not exist`,
      },
    ];
  }
  const entries = parseCodeowners(ctx.read(codeowners)).map((entry) => ({
    ...entry,
    compiled: compileOwnersPattern(entry.pattern),
  }));
  const excludes = ctx.config.owners.exclude.map(globToRegExp);
  const files = listGitFiles(ctx.root) ?? findFiles(ctx.root, ["**"]);
  const findings: Finding[] = [];
  for (const file of files) {
    if (excludes.some((regex) => regex.test(file))) continue;
    let owner: (typeof entries)[number] | undefined;
    for (const entry of entries) {
      if (ownersPatternMatches(entry.compiled, file)) owner = entry;
    }
    if (owner && owner.owners.length > 0) continue;
    findings.push({
      file,
      line: 1,
      column: 1,
      code: "DOC009",
      message: owner
        ? `the last CODEOWNERS pattern that matches this file, "${owner.pattern}" on line ${owner.line} of ${codeowners}, names no owner`
        : `no pattern in ${codeowners} matches this file; add one with an owner`,
    });
  }
  return findings;
}
