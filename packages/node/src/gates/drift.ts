import type { Finding } from "../findings.js";
import { escapeRegExp } from "../glob.js";
import {
  indexNames,
  staleReason,
  toReference,
  type NameIndex,
  type Surface,
} from "../surface/model.js";
import type { GateContext } from "./context.js";

/** A surface grouped by id: overloads and accessor pairs joined. */
function byId(
  surface: Surface,
): Map<string, { signature: string; doc: string; decl: Surface["declarations"][number] }> {
  const map = new Map<
    string,
    { signature: string; doc: string; decl: Surface["declarations"][number] }
  >();
  for (const decl of surface.declarations) {
    const entry = map.get(decl.id);
    if (entry) {
      entry.signature += `\n${decl.signature}`;
      entry.doc += `\n${decl.doc ?? ""}`;
    } else map.set(decl.id, { signature: decl.signature, doc: decl.doc ?? "", decl });
  }
  return map;
}

const mentions = (text: string, name: string): boolean =>
  new RegExp(`(^|[^\\w$])${escapeRegExp(name)}([^\\w$]|$)`).test(text);

/**
 * DOC005 signature-change-documented: every id whose signature differs between `base` and `head` needs a
 * changed doc comment, or a changed docs page that mentions its name.
 */
export function checkSignatureChanges(ctx: GateContext, head: Surface, base: Surface): Finding[] {
  if (!ctx.base) return [];
  const changedDocs = ctx.docs
    .filter((file) => ctx.base!.changed.has(file))
    .map((file) => ctx.read(file));
  const before = byId(base);
  const findings: Finding[] = [];
  for (const [id, now] of byId(head)) {
    const old = before.get(id);
    if (!old || old.signature === now.signature || old.doc !== now.doc) continue;
    const name = id.slice(id.lastIndexOf(".") + 1);
    if (changedDocs.some((text) => mentions(text, name))) continue;
    findings.push({
      file: now.decl.file,
      line: now.decl.line,
      column: now.decl.column,
      code: "DOC005",
      message: `the signature of \`${id}\` changed (was \`${old.signature.replace(/\n/g, " | ")}\`) but neither its doc comment nor a docs page that mentions \`${name}\` changed`,
    });
  }
  return findings;
}

/** DOC006 no-stale-doc-references, over the Markdown files' inline code and the doc comments' links. */
export function checkStaleReferences(ctx: GateContext, head: Surface, base?: Surface): Finding[] {
  const headIndex = indexNames(head);
  const baseIndex: NameIndex | undefined = base ? indexNames(base) : undefined;
  const ignored = new Set(ctx.config.drift.ignoreReferences);
  const findings: Finding[] = [];
  const check = (text: string, file: string, line: number, column: number, where: string): void => {
    const reference = toReference(text);
    if (!reference || ignored.has(reference)) return;
    const reason = staleReason(reference, headIndex, baseIndex);
    if (reason) {
      findings.push({
        file,
        line,
        column,
        code: "DOC006",
        message: `${where} references ${reason}`,
      });
    }
  };
  if (head.declarations.length > 0 || head.containers.length > 0) {
    for (const file of ctx.docs) {
      for (const span of ctx.markdown(file).spans)
        check(span.text, file, span.line, span.column, "this page");
    }
  }
  for (const decl of head.declarations) {
    for (const ref of decl.references) {
      check(ref.name, decl.file, ref.line, ref.column, `the doc comment of \`${decl.id}\``);
    }
  }
  return findings;
}
