/** How a finding affects the run: `error` fails it, `warn` is printed only, `off` is not reported. */
export type Severity = "error" | "warn" | "off";

/** The gates, each a group of rules that run together. `owners` runs only when DOC009 is turned on. */
export type GateName = "samples" | "commands" | "api" | "drift" | "changelog" | "owners";

/** One rule: its stable code, its name and the gate that runs it. */
export interface RuleInfo {
  /** Stable code, `DOC001` to `DOC009`. Codes are never reused. */
  readonly code: string;
  /** Kebab-case name, the same in every language. */
  readonly name: string;
  /** The gate that runs the rule. */
  readonly gate: GateName;
  /** Whether the rule needs a base commit (`--base`) to compare against. */
  readonly needsBase: boolean;
  /** One line on what the rule checks. */
  readonly description: string;
  /** The severity the rule has when `rules` in the config does not set one: `off` for opt-in rules. */
  readonly defaultSeverity: Severity;
}

/** Every rule, in code order. The Python and C# packages list the same codes and names. */
export const RULES: readonly RuleInfo[] = [
  {
    code: "DOC001",
    name: "code-sample-compiles",
    gate: "samples",
    needsBase: false,
    description: "Fenced code samples in Markdown compile or type-check.",
    defaultSeverity: "error",
  },
  {
    code: "DOC002",
    name: "readme-command-runs",
    gate: "commands",
    needsBase: false,
    description:
      "Shell blocks tagged `test` exit with the expected code and print the expected output.",
    defaultSeverity: "error",
  },
  {
    code: "DOC003",
    name: "public-api-documented",
    gate: "api",
    needsBase: false,
    description: "Every exported symbol has a doc comment.",
    defaultSeverity: "error",
  },
  {
    code: "DOC004",
    name: "doc-params-match",
    gate: "api",
    needsBase: false,
    description: "Parameter names in a doc comment match the signature.",
    defaultSeverity: "error",
  },
  {
    code: "DOC005",
    name: "signature-change-documented",
    gate: "drift",
    needsBase: true,
    description:
      "A changed public signature comes with a change to its doc comment or to a docs page.",
    defaultSeverity: "error",
  },
  {
    code: "DOC006",
    name: "no-stale-doc-references",
    gate: "drift",
    needsBase: false,
    description: "Docs and doc comments do not reference symbols that no longer exist.",
    defaultSeverity: "error",
  },
  {
    code: "DOC007",
    name: "version-bump-has-changelog",
    gate: "changelog",
    needsBase: true,
    description: "A package whose version changes also changes its changelog.",
    defaultSeverity: "error",
  },
  {
    code: "DOC008",
    name: "changelog-has-version",
    gate: "changelog",
    needsBase: false,
    description: "A package's changelog has a heading for its current version.",
    defaultSeverity: "error",
  },
  {
    code: "DOC009",
    name: "codeowners-coverage",
    gate: "owners",
    needsBase: false,
    description: "Every file has an owner in CODEOWNERS (off by default).",
    defaultSeverity: "off",
  },
];

/** Looks up a rule by code (`DOC003`) or name (`public-api-documented`). */
export function findRule(codeOrName: string): RuleInfo | undefined {
  const key = codeOrName.trim();
  return RULES.find((rule) => rule.code === key.toUpperCase() || rule.name === key);
}
