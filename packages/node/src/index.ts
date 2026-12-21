/**
 * docs-drift-gates: CI gates that keep docs in step with the code. Markdown code samples compile, tagged
 * README commands run, every exported symbol is documented with matching parameter names, docs follow
 * signature changes, every version bump comes with a changelog entry, and, when turned on, every file has an
 * owner in CODEOWNERS.
 *
 * @packageDocumentation
 */
import path from "node:path";
import { loadConfig, severityOf, type GatesConfig } from "./config.js";
import { sortFindings, type Finding } from "./findings.js";
import { checkSurfaceDocs } from "./gates/api.js";
import { runChangelogGate } from "./gates/changelog.js";
import { runCommandsGate } from "./gates/commands.js";
import { createContext } from "./gates/context.js";
import { checkSignatureChanges, checkStaleReferences } from "./gates/drift.js";
import { runOwnersGate } from "./gates/owners.js";
import { runSamplesGate } from "./gates/samples.js";
import { resolveBase, withBaseTree } from "./git.js";
import { excludeIds, type Surface } from "./surface/model.js";
import { extractTypeScriptSurface } from "./surface/typescript.js";
import { RULES, type GateName } from "./rules.js";

export {
  CONFIG_FILE,
  ConfigError,
  loadConfig,
  type GatesConfig,
  type PackageConfig,
} from "./config.js";
export { formatFindings, type Finding, type OutputFormat } from "./findings.js";
export { parseMarkdown, type CodeBlock, type InlineSpan, type MarkdownDoc } from "./markdown.js";
export { readManifestVersion, type ManifestVersion } from "./gates/changelog.js";
export { RULES, findRule, type GateName, type RuleInfo, type Severity } from "./rules.js";
export type { ApiDeclaration, DocParam, DocReference, Surface } from "./surface/model.js";

/**
 * The gates `docs-gates check` runs: all but `commands`, which is slow and runs on its own. `owners` runs only
 * when DOC009 is turned on in the config.
 */
export const DEFAULT_GATES: readonly GateName[] = [
  "samples",
  "api",
  "drift",
  "changelog",
  "owners",
];

/** Options of {@link runGates}. */
export interface RunOptions {
  /** The folder to check. Default: the current directory. */
  root?: string;
  /** A ref to compare with, such as `origin/main`; DOC005, DOC007 and part of DOC006 need it. */
  base?: string;
  /** The gates to run. Default {@link DEFAULT_GATES}. */
  gates?: readonly GateName[];
  /** Docker image for the `commands` gate, overriding `commands.container` in the config. */
  container?: string;
  /** A config to use instead of reading `docs-gates.json`. */
  config?: GatesConfig;
}

/** What {@link runGates} found. */
export interface RunResult {
  /** Every finding that is not turned off, sorted, each with its severity. */
  findings: Finding[];
  /** Notes about checks that did not run, such as rules that need a base. */
  notes: string[];
  /** How many findings are errors. A run passes when this is 0. */
  errors: number;
}

/**
 * Extracts the TypeScript public API of a project, as the API and drift gates see it.
 *
 * @param root - The project folder.
 * @param config - The config; read from `root` when omitted.
 */
export function extractSurface(root: string, config: GatesConfig = loadConfig(root)): Surface {
  return excludeIds(extractTypeScriptSurface(root, config), config.api.exclude);
}

/**
 * Runs the gates and returns their findings.
 *
 * @param options - What to check and how.
 * @returns The findings, sorted, with their severities.
 */
export function runGates(options: RunOptions = {}): RunResult {
  const root = path.resolve(options.root ?? process.cwd());
  const config = options.config ?? loadConfig(root);
  const gates = new Set(options.gates ?? DEFAULT_GATES);
  // Only drift and changelog compare with the base: the other gates run without its history.
  const usesBase = gates.has("drift") || gates.has("changelog");
  const base = options.base && usesBase ? resolveBase(root, options.base) : undefined;
  const ctx = createContext(root, config, base);
  const notes: string[] = [];
  const findings: Finding[] = [];
  let head: Surface | undefined;
  const headSurface = (): Surface => (head ??= extractSurface(root, config));

  if (gates.has("samples")) findings.push(...runSamplesGate(ctx));
  if (gates.has("commands")) findings.push(...runCommandsGate(ctx, options.container));
  if (gates.has("api")) findings.push(...checkSurfaceDocs(ctx, headSurface()));
  if (gates.has("drift")) {
    const baseSurface = base
      ? withBaseTree(root, base, (dir) => extractSurface(dir, config))
      : undefined;
    if (baseSurface) findings.push(...checkSignatureChanges(ctx, headSurface(), baseSurface));
    findings.push(...checkStaleReferences(ctx, headSurface(), baseSurface));
  }
  if (gates.has("changelog")) findings.push(...runChangelogGate(ctx));
  if (gates.has("owners") && severityOf(config, "DOC009") !== "off") {
    findings.push(...runOwnersGate(ctx));
  }
  if (!base) {
    const needBase = RULES.filter((rule) => rule.needsBase && gates.has(rule.gate)).map(
      (rule) => rule.code,
    );
    if (needBase.length > 0) notes.push(`${needBase.join(" and ")} need --base <ref>; skipped`);
  }

  const kept = sortFindings(
    findings
      .map((finding) => ({ ...finding, severity: severityOf(config, finding.code) }))
      .filter((finding) => finding.severity !== "off"),
  );
  return { findings: kept, notes, errors: kept.filter((f) => f.severity === "error").length };
}
