import { existsSync, readdirSync } from "node:fs";
import path from "node:path";
import type { PackageConfig } from "../config.js";
import type { Finding } from "../findings.js";
import { showAtBase } from "../git.js";
import { escapeRegExp, findFiles } from "../glob.js";
import type { GateContext } from "./context.js";

/** A version read from a manifest, with the line it is on. */
export interface ManifestVersion {
  /** The version, such as `1.2.0`. */
  version: string;
  /** 1-based line of the version. */
  line: number;
}

const lineOf = (text: string, index: number): number => text.slice(0, index).split("\n").length;

/**
 * Reads the version of a `package.json`, `pyproject.toml` (`[project]` or `[tool.poetry]`), `.csproj` or
 * `.props` file (`<Version>`, `<VersionPrefix>` with `<VersionSuffix>`, or `<PackageVersion>`).
 *
 * @param file - The manifest's file name; its extension picks the format.
 * @param text - The manifest's content.
 * @returns The version, or undefined when the manifest has none or computes it (`$(...)`).
 */
export function readManifestVersion(file: string, text: string): ManifestVersion | undefined {
  const name = path.basename(file).toLowerCase();
  if (name === "package.json") {
    let version: unknown;
    try {
      version = (JSON.parse(text) as Record<string, unknown>).version;
    } catch {
      return undefined;
    }
    if (typeof version !== "string") return undefined;
    const match = /"version"\s*:/.exec(text);
    return { version, line: match ? lineOf(text, match.index) : 1 };
  }
  if (name.endsWith(".toml")) {
    let table = "";
    const lines = text.split(/\r?\n/);
    for (let i = 0; i < lines.length; i++) {
      const line = lines[i]!.trim();
      const header = /^\[([^\]]+)\]/.exec(line);
      if (header) table = header[1]!.trim();
      else if (table === "project" || table === "tool.poetry") {
        const match = /^version\s*=\s*["']([^"']+)["']/.exec(line);
        if (match) return { version: match[1]!, line: i + 1 };
      }
    }
    return undefined;
  }
  const tag = (element: string): { value: string; index: number } | undefined => {
    const match = new RegExp(`<${element}>\\s*([^<]*?)\\s*</${element}>`).exec(text);
    return match ? { value: match[1]!, index: match.index } : undefined;
  };
  const found = tag("Version") ?? tag("VersionPrefix") ?? tag("PackageVersion");
  if (!found || found.value.includes("$(")) return undefined;
  let version = found.value;
  const suffix = tag("VersionSuffix");
  if (!tag("Version") && tag("VersionPrefix") && suffix && !suffix.value.includes("$(")) {
    version = `${version}-${suffix.value}`;
  }
  return { version, line: lineOf(text, found.index) };
}

const CHANGELOG_NAMES = ["changelog.md", "changes.md", "history.md"];

/** The nearest changelog at or above `dir` (relative to the root), or undefined. */
export function findChangelog(root: string, dir: string): string | undefined {
  let current = dir;
  for (;;) {
    const abs = path.join(root, current);
    if (existsSync(abs)) {
      const hit = readdirSync(abs)
        .sort()
        .find((entry) => CHANGELOG_NAMES.includes(entry.toLowerCase()));
      if (hit) return current ? `${current}/${hit}` : hit;
    }
    if (!current) return undefined;
    const parent = path.posix.dirname(current);
    current = parent === "." ? "" : parent;
  }
}

/** The packages to check: the configured ones, or every manifest under the root that has a version. */
export function discoverPackages(ctx: GateContext): Required<PackageConfig>[] {
  const configured = ctx.config.packages;
  const manifests =
    configured?.map((p) => p.manifest) ??
    findFiles(
      ctx.root,
      ["**/package.json", "**/pyproject.toml", "**/*.csproj", "**/Directory.Build.props"],
      ctx.config.exclude,
    ).filter((file) => readManifestVersion(file, ctx.read(file)) !== undefined);
  return manifests.map((manifest, i) => {
    const dir = path.posix.dirname(manifest);
    const changelog =
      configured?.[i]?.changelog ?? findChangelog(ctx.root, dir === "." ? "" : dir) ?? "";
    return { manifest, changelog };
  });
}

/** The version as it appears in a heading: not part of a longer version (`1.2.3` is not in `1.2.30`). */
const headingHasVersion = (line: string, version: string): boolean =>
  new RegExp(`(^|[^\\w.])v?${escapeRegExp(version)}(?![\\w-]|\\.\\d)`).test(line);

/** DOC007 version-bump-has-changelog and DOC008 changelog-has-version. */
export function runChangelogGate(ctx: GateContext): Finding[] {
  const findings: Finding[] = [];
  for (const pkg of discoverPackages(ctx)) {
    if (!existsSync(path.join(ctx.root, pkg.manifest))) {
      findings.push({
        file: pkg.manifest,
        line: 1,
        column: 1,
        code: "DOC007",
        message: `configured manifest ${pkg.manifest} does not exist`,
      });
      continue;
    }
    const head = readManifestVersion(pkg.manifest, ctx.read(pkg.manifest));
    if (!head) continue;
    const hasChangelog = pkg.changelog !== "" && existsSync(path.join(ctx.root, pkg.changelog));
    if (ctx.base) {
      const old = showAtBase(ctx.root, ctx.base, pkg.manifest);
      const before = old === undefined ? undefined : readManifestVersion(pkg.manifest, old);
      if (before && before.version !== head.version && !ctx.base.changed.has(pkg.changelog)) {
        findings.push({
          file: pkg.manifest,
          line: head.line,
          column: 1,
          code: "DOC007",
          message: hasChangelog
            ? `version changed from ${before.version} to ${head.version} but ${pkg.changelog} did not change; add an entry for ${head.version}`
            : `version changed from ${before.version} to ${head.version} but the package has no changelog; add a CHANGELOG.md with an entry for ${head.version}`,
        });
      }
    }
    if (hasChangelog) {
      const lines = ctx.read(pkg.changelog).split(/\r?\n/);
      const found = lines.some(
        (line) => /^#{1,6}\s/.test(line) && headingHasVersion(line, head.version),
      );
      if (!found) {
        findings.push({
          file: pkg.changelog,
          line: 1,
          column: 1,
          code: "DOC008",
          message: `no heading for version ${head.version} of ${pkg.manifest}; add one (for example "## ${head.version}")`,
        });
      }
    }
  }
  return findings;
}
