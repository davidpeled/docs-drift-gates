import type { Finding } from "../findings.js";
import type { ApiDeclaration, Surface } from "../surface/model.js";
import type { GateContext } from "./context.js";

/** DOC004 for one declaration: documented parameter names must match the signature's. */
function checkParams(decl: ApiDeclaration, requireParams: boolean): Finding[] {
  if (!decl.params || decl.inheritsDoc) return [];
  if (decl.docParams.length === 0 && (!requireParams || decl.doc === undefined)) return [];
  const findings: Finding[] = [];
  const named = decl.params.filter((p): p is string => p !== null);
  let slack = decl.params.length - named.length; // destructured parameters take any one name
  const documented = new Set<string>();
  for (const param of decl.docParams) {
    if (documented.has(param.name)) continue;
    documented.add(param.name);
    if (named.includes(param.name)) continue;
    if (slack > 0) {
      slack--;
      continue;
    }
    findings.push({
      file: decl.file,
      line: param.line,
      column: 1,
      code: "DOC004",
      message: `the doc comment of \`${decl.id}\` documents parameter \`${param.name}\`, which the signature does not have (parameters: ${named.join(", ") || "none"})`,
    });
  }
  for (const name of named) {
    if (documented.has(name)) continue;
    findings.push({
      file: decl.file,
      line: decl.line,
      column: decl.column,
      code: "DOC004",
      message: `parameter \`${name}\` of \`${decl.id}\` is not documented in its doc comment`,
    });
  }
  return findings;
}

/** DOC003 public-api-documented and DOC004 doc-params-match over a surface. */
export function checkSurfaceDocs(ctx: GateContext, surface: Surface): Finding[] {
  const findings: Finding[] = [];
  const documentedIds = new Set(
    surface.declarations.filter((d) => d.doc !== undefined).map((d) => d.id),
  );
  for (const decl of surface.declarations) {
    if (decl.requiresDoc && decl.doc === undefined && !documentedIds.has(decl.id)) {
      findings.push({
        file: decl.file,
        line: decl.line,
        column: decl.column,
        code: "DOC003",
        message: `exported ${decl.kind} \`${decl.id}\` has no doc comment; document it, or mark it internal if it is not public API`,
      });
    }
    findings.push(...checkParams(decl, ctx.config.api.requireParams));
  }
  return findings;
}
