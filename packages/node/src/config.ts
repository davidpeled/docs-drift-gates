import { existsSync, readFileSync } from "node:fs";
import path from "node:path";
import { findRule, type Severity } from "./rules.js";

/** A package whose version and changelog the changelog gate compares. */
export interface PackageConfig {
  /** The manifest holding the version: `package.json`, `pyproject.toml`, a `.csproj` or `Directory.Build.props`. */
  manifest: string;
  /** The changelog. Defaults to the nearest `CHANGELOG.md` at or above the manifest's folder. */
  changelog?: string;
}

/** `docs-gates.json`, shared by the TypeScript, Python and C# packages. Every key is optional. */
export interface GatesConfig {
  /** Markdown files the gates read. Default `["**\/*.md"]`. */
  docs: string[];
  /** Files no gate reads. Default `["**\/CHANGELOG.md"]`: changelogs quote old APIs on purpose. */
  exclude: string[];
  /** Severity per rule, keyed by code or name. Rules not listed get their default: `error`, or `off` for DOC009. */
  rules: Record<string, Severity>;
  /** The README command gate. */
  commands: {
    /** Seconds a block may run. Default 120. */
    timeout: number;
    /** Shell that runs each block. Default `bash`. */
    shell: string;
    /** Docker image to run each block in a fresh container; unset runs on the host. */
    container?: string;
  };
  /** The API gate. */
  api: {
    /** Require an `@param` for every parameter, even when a doc comment documents none. Default false. */
    requireParams: boolean;
    /** Symbol ids (globs over `.`-separated names) the API gate and the drift gate skip. */
    exclude: string[];
  };
  /** The drift gate. */
  drift: {
    /** Names that are never reported as stale references. */
    ignoreReferences: string[];
  };
  /** The CODEOWNERS gate (DOC009, off unless `rules` turns it on). */
  owners: {
    /** The CODEOWNERS file. Default: the first of `.github/CODEOWNERS`, `CODEOWNERS` and `docs/CODEOWNERS`. */
    file?: string;
    /** Files (globs) that need no owner. */
    exclude: string[];
  };
  /** Packages for the changelog gate. Default: every versioned manifest found under the root. */
  packages?: PackageConfig[];
  /** TypeScript settings. */
  typescript: {
    /** Entry points whose exports are the public API (globs). Default `src/index.ts` when it exists. */
    entry: string[];
    /** tsconfig the samples compile with. Default `tsconfig.json` when it exists. */
    tsconfig?: string;
    /** Compiler options laid over the tsconfig for samples, such as `paths` to map a package to its source. */
    compilerOptions: Record<string, unknown>;
  };
}

/** The name of the config file at the root. */
export const CONFIG_FILE = "docs-gates.json";

const DEFAULTS: GatesConfig = {
  docs: ["**/*.md"],
  exclude: ["**/CHANGELOG.md"],
  rules: {},
  commands: { timeout: 120, shell: "bash" },
  api: { requireParams: false, exclude: [] },
  drift: { ignoreReferences: [] },
  owners: { exclude: [] },
  typescript: { entry: [], compilerOptions: {} },
};

/** Thrown for a config the gates cannot use; the CLI exits with code 2. */
export class ConfigError extends Error {
  override name = "ConfigError";
}

const isObject = (value: unknown): value is Record<string, unknown> =>
  typeof value === "object" && value !== null && !Array.isArray(value);

/**
 * Reads `docs-gates.json` from `root` (or the `docsGates` key of `root/package.json`) and fills in the defaults.
 *
 * @param root - The folder the gates run in; paths in the config are relative to it.
 * @returns The config with every default filled in.
 */
export function loadConfig(root: string): GatesConfig {
  let raw: unknown = {};
  const file = path.join(root, CONFIG_FILE);
  const manifest = path.join(root, "package.json");
  if (existsSync(file)) {
    try {
      raw = JSON.parse(readFileSync(file, "utf8"));
    } catch (error) {
      throw new ConfigError(`${CONFIG_FILE}: ${(error as Error).message}`);
    }
  } else if (existsSync(manifest)) {
    try {
      raw = (JSON.parse(readFileSync(manifest, "utf8")) as Record<string, unknown>).docsGates ?? {};
    } catch {
      raw = {};
    }
  }
  if (!isObject(raw)) throw new ConfigError(`${CONFIG_FILE} must hold a JSON object`);
  return resolveConfig(raw, root);
}

function stringList(value: unknown, key: string, fallback: string[]): string[] {
  if (value === undefined) return fallback;
  if (!Array.isArray(value) || value.some((v) => typeof v !== "string")) {
    throw new ConfigError(`${CONFIG_FILE}: "${key}" must be an array of strings`);
  }
  return value as string[];
}

/** Fills in the defaults of a parsed config object and checks its types. */
export function resolveConfig(raw: Record<string, unknown>, root: string): GatesConfig {
  const section = (key: string): Record<string, unknown> => {
    const value = raw[key];
    if (value === undefined) return {};
    if (!isObject(value)) throw new ConfigError(`${CONFIG_FILE}: "${key}" must be an object`);
    return value;
  };
  const rules: Record<string, Severity> = {};
  for (const [key, value] of Object.entries(section("rules"))) {
    const rule = findRule(key);
    if (!rule) throw new ConfigError(`${CONFIG_FILE}: unknown rule "${key}" in "rules"`);
    if (value !== "error" && value !== "warn" && value !== "off") {
      throw new ConfigError(`${CONFIG_FILE}: rule "${key}" must be "error", "warn" or "off"`);
    }
    rules[rule.code] = value;
  }
  const commands = section("commands");
  const api = section("api");
  const drift = section("drift");
  const owners = section("owners");
  const ts = section("typescript");
  let packages: PackageConfig[] | undefined;
  if (raw.packages !== undefined) {
    if (!Array.isArray(raw.packages))
      throw new ConfigError(`${CONFIG_FILE}: "packages" must be an array`);
    packages = raw.packages.map((entry: unknown) => {
      if (!isObject(entry) || typeof entry.manifest !== "string") {
        throw new ConfigError(`${CONFIG_FILE}: each "packages" entry needs a "manifest" string`);
      }
      return typeof entry.changelog === "string"
        ? { manifest: entry.manifest, changelog: entry.changelog }
        : { manifest: entry.manifest };
    });
  }
  const defaultEntry = existsSync(path.join(root, "src/index.ts")) ? ["src/index.ts"] : [];
  const defaultTsconfig = existsSync(path.join(root, "tsconfig.json"))
    ? "tsconfig.json"
    : undefined;
  const timeout = commands.timeout ?? DEFAULTS.commands.timeout;
  if (typeof timeout !== "number" || timeout <= 0) {
    throw new ConfigError(
      `${CONFIG_FILE}: "commands.timeout" must be a positive number of seconds`,
    );
  }
  const config: GatesConfig = {
    docs: stringList(raw.docs, "docs", DEFAULTS.docs),
    exclude: stringList(raw.exclude, "exclude", DEFAULTS.exclude),
    rules,
    commands: {
      timeout,
      shell: typeof commands.shell === "string" ? commands.shell : DEFAULTS.commands.shell,
      ...(typeof commands.container === "string" ? { container: commands.container } : {}),
    },
    api: {
      requireParams: api.requireParams === true,
      exclude: stringList(api.exclude, "api.exclude", []),
    },
    drift: { ignoreReferences: stringList(drift.ignoreReferences, "drift.ignoreReferences", []) },
    owners: {
      ...(typeof owners.file === "string" ? { file: owners.file } : {}),
      exclude: stringList(owners.exclude, "owners.exclude", []),
    },
    typescript: {
      entry: stringList(ts.entry, "typescript.entry", defaultEntry),
      compilerOptions: isObject(ts.compilerOptions) ? ts.compilerOptions : {},
    },
  };
  const tsconfig = typeof ts.tsconfig === "string" ? ts.tsconfig : defaultTsconfig;
  if (tsconfig) config.typescript.tsconfig = tsconfig;
  if (packages) config.packages = packages;
  return config;
}

/** The severity a finding of `code` gets under `config`. */
export function severityOf(config: GatesConfig, code: string): Severity {
  return config.rules[code] ?? findRule(code)?.defaultSeverity ?? "error";
}
