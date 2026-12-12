import { readdirSync } from "node:fs";
import path from "node:path";

/** Folders never walked: dependencies, build output, caches and VCS metadata. */
export const SKIPPED_DIRS = new Set([
  ".git",
  "node_modules",
  "dist",
  "bin",
  "obj",
  ".venv",
  "venv",
  "__pycache__",
  ".nx",
  ".tox",
  ".mypy_cache",
  ".pytest_cache",
  ".ruff_cache",
  "coverage",
]);

/** `text` with every regular expression metacharacter escaped, like Python's `re.escape` and .NET's `Regex.Escape`. */
export function escapeRegExp(text: string): string {
  return text.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
}

/**
 * Turns a glob into a regular expression over `/`-separated relative paths. `**` matches any number of path
 * segments (zero included), `*` anything within a segment and `?` one character. The whole path must match.
 */
export function globToRegExp(glob: string): RegExp {
  let source = "";
  const pattern = glob.replace(/^\.\//, "");
  for (let i = 0; i < pattern.length; i++) {
    const char = pattern[i]!;
    if (char === "*") {
      if (pattern[i + 1] === "*") {
        const slash = pattern[i + 2] === "/";
        source += slash ? "(?:.*/)?" : ".*";
        i += slash ? 2 : 1;
      } else {
        source += "[^/]*";
      }
    } else if (char === "?") {
      source += "[^/]";
    } else {
      source += char.replace(/[.+^${}()|[\]\\]/g, "\\$&");
    }
  }
  return new RegExp(`^${source}$`);
}

/** Whether `file` (relative, `/`-separated) matches any of `globs`. */
export function matchesAny(file: string, globs: readonly string[]): boolean {
  return globs.some((glob) => globToRegExp(glob).test(file));
}

/** Every file under `root` (relative, `/`-separated, sorted) that matches `include` and not `exclude`. */
export function findFiles(
  root: string,
  include: readonly string[],
  exclude: readonly string[] = [],
): string[] {
  const includes = include.map(globToRegExp);
  const excludes = exclude.map(globToRegExp);
  const found: string[] = [];
  const walk = (dir: string, prefix: string): void => {
    for (const entry of readdirSync(dir, { withFileTypes: true })) {
      const rel = prefix ? `${prefix}/${entry.name}` : entry.name;
      if (entry.isDirectory()) {
        if (!SKIPPED_DIRS.has(entry.name)) walk(path.join(dir, entry.name), rel);
      } else if (entry.isFile()) {
        if (includes.some((r) => r.test(rel)) && !excludes.some((r) => r.test(rel)))
          found.push(rel);
      }
    }
  };
  walk(root, "");
  return found.sort();
}
