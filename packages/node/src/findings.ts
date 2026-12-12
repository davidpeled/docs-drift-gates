import { findRule, type Severity } from "./rules.js";

/** One problem a gate found. Paths are relative to the root, with `/` separators. */
export interface Finding {
  /** The file the problem is in. */
  file: string;
  /** 1-based line. */
  line: number;
  /** 1-based column. */
  column: number;
  /** Rule code, such as `DOC003`. */
  code: string;
  /** What is wrong and, where it helps, how to fix it. */
  message: string;
  /** Set when the findings are resolved against the configured severities. */
  severity?: Severity;
}

/** Output formats of the CLI. */
export type OutputFormat = "text" | "json" | "github";

/** Formats findings for the terminal (`text`), for tools (`json`) or as GitHub Actions annotations (`github`). */
export function formatFindings(findings: readonly Finding[], format: OutputFormat): string {
  if (format === "json") {
    return JSON.stringify(
      findings.map((f) => ({ ...f, rule: findRule(f.code)?.name ?? f.code })),
      null,
      2,
    );
  }
  return findings
    .map((f) => {
      const severity = f.severity === "warn" ? "warning" : "error";
      const rule = findRule(f.code)?.name ?? "";
      if (format === "github") {
        const message = f.message.replace(/%/g, "%25").replace(/\r/g, "%0D").replace(/\n/g, "%0A");
        return `::${severity} file=${f.file},line=${f.line},col=${f.column},title=${f.code} ${rule}::${message}`;
      }
      return `${f.file}:${f.line}:${f.column}: ${severity} ${f.code} ${rule}: ${f.message}`;
    })
    .join("\n");
}

/** Sorts findings by file, line, column and code, so output is stable across runs and languages. */
export function sortFindings(findings: Finding[]): Finding[] {
  return findings.sort(
    (a, b) =>
      (a.file < b.file ? -1 : a.file > b.file ? 1 : 0) ||
      a.line - b.line ||
      a.column - b.column ||
      (a.code < b.code ? -1 : a.code > b.code ? 1 : 0),
  );
}
