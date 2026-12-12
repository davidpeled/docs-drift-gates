import { createRequire } from "node:module";
import path from "node:path";
import type * as TS from "typescript";
import type { GatesConfig } from "../config.js";
import { findFiles } from "../glob.js";
import {
  compareDeclarations,
  normalizeDoc,
  normalizeSignature,
  type ApiDeclaration,
  type DocParam,
  type DocReference,
  type Surface,
} from "./model.js";

/**
 * Loads the `typescript` package: the project's own copy when it has one, else the one installed next to
 * this package. Throws with an install hint when neither exists.
 *
 * @param root - The project folder to resolve `typescript` from first.
 */
export function loadTypeScript(root: string): typeof TS {
  for (const from of [path.join(root, "package.json"), import.meta.url]) {
    try {
      return createRequire(from)("typescript") as typeof TS;
    } catch {
      // try the next location
    }
  }
  throw new Error(
    "the TypeScript gates need the `typescript` package: npm install --save-dev typescript",
  );
}

const HIDDEN_TAGS = new Set(["internal", "hidden", "ignore", "private"]);
const LINK = /\{@link(?:code|plain)?\s+([^\s|}]+)/g;

const toPosix = (file: string): string => file.split(path.sep).join("/");

/** Compiler options from the configured tsconfig, if any, for the files under `root`. */
export function readCompilerOptions(
  ts: typeof TS,
  root: string,
  config: GatesConfig,
): TS.CompilerOptions {
  if (!config.typescript.tsconfig) return {};
  const file = path.join(root, config.typescript.tsconfig);
  const parsed = ts.getParsedCommandLineOfConfigFile(
    file,
    {},
    {
      ...ts.sys,
      onUnRecoverableConfigFileDiagnostic: () => undefined,
    },
  );
  return parsed?.options ?? {};
}

/**
 * Extracts the public API of the TypeScript entry points in `config.typescript.entry`: every symbol they
 * export, with the public and protected members of exported classes and interfaces.
 *
 * @param root - The project folder; the entry globs are relative to it.
 * @param config - The resolved config.
 */
export function extractTypeScriptSurface(root: string, config: GatesConfig): Surface {
  const entries = findFiles(root, config.typescript.entry).map((file) => path.join(root, file));
  if (entries.length === 0) return { declarations: [], containers: [], aliases: [] };
  const ts = loadTypeScript(root);
  const options: TS.CompilerOptions = {
    ...readCompilerOptions(ts, root, config),
    noEmit: true,
    allowJs: true,
    skipLibCheck: true,
  };
  const program = ts.createProgram(entries, options);
  const checker = program.getTypeChecker();
  const declarations: ApiDeclaration[] = [];
  const seen = new Set<TS.Node>();

  const inProject = (node: TS.Node): boolean => {
    const sf = node.getSourceFile();
    return !program.isSourceFileDefaultLibrary(sf) && !sf.fileName.includes("/node_modules/");
  };

  const jsDocOf = (node: TS.Node): TS.JSDoc | undefined => {
    const docs = ts.getJSDocCommentsAndTags(node).filter(ts.isJSDoc);
    return docs[docs.length - 1];
  };

  const tagNames = (doc: TS.JSDoc | undefined): string[] =>
    (doc?.tags ?? []).map((tag) => tag.tagName.text.toLowerCase());

  const isHidden = (node: TS.Node): boolean =>
    tagNames(jsDocOf(node)).some((tag) => HIDDEN_TAGS.has(tag));

  const position = (node: TS.Node): { line: number; column: number } => {
    const sf = node.getSourceFile();
    const { line, character } = sf.getLineAndCharacterOfPosition(node.getStart(sf));
    return { line: line + 1, column: character + 1 };
  };

  const signatureText = (node: TS.Node, end: number): string => {
    const sf = node.getSourceFile();
    const text = sf.text.slice(node.getStart(sf), end);
    return normalizeSignature(
      text.replace(/^((export|default|declare|public)\s+)+/, "").replace(/[{=]\s*$/, ""),
    );
  };

  const describe = (
    node: TS.Node,
    id: string,
    kind: string,
    signature: string,
    extra: Partial<ApiDeclaration> = {},
    docFrom: TS.Node = node,
  ): ApiDeclaration => {
    const doc = jsDocOf(docFrom);
    const sf = docFrom.getSourceFile();
    const documented = doc !== undefined && (Boolean(doc.comment) || (doc.tags?.length ?? 0) > 0);
    const docParams: DocParam[] = [];
    const references: DocReference[] = [];
    if (doc) {
      for (const tag of doc.tags ?? []) {
        if (ts.isJSDocParameterTag(tag)) {
          const name = tag.name.getText(sf);
          if (!name.includes(".")) {
            docParams.push({
              name,
              line: sf.getLineAndCharacterOfPosition(tag.getStart(sf)).line + 1,
            });
          }
        }
      }
      const text = doc.getText(sf);
      const start = doc.getStart(sf);
      for (const match of text.matchAll(LINK)) {
        const at = sf.getLineAndCharacterOfPosition(start + match.index);
        references.push({
          name: match[1]!.replace(/#/g, ".").replace(/\(\)$/, ""),
          line: at.line + 1,
          column: at.character + 1,
        });
      }
    }
    const named = (node as { name?: TS.Node }).name ?? node;
    const at = position(named);
    return {
      id,
      kind,
      signature,
      ...(documented ? { doc: normalizeDoc(doc.getText(sf).replace(/^\s*\*+/gm, "")) } : {}),
      file: toPosix(path.relative(root, sf.fileName)),
      line: at.line,
      column: at.column,
      requiresDoc: true,
      docParams,
      inheritsDoc: tagNames(doc).includes("inheritdoc"),
      references,
      ...extra,
    };
  };

  const paramsOf = (node: TS.SignatureDeclarationBase): (string | null)[] =>
    node.parameters
      .filter((p) => !(ts.isIdentifier(p.name) && p.name.text === "this"))
      .map((p) => (ts.isIdentifier(p.name) ? p.name.text : null));

  const callableEnd = (
    node: TS.SignatureDeclarationBase & { body?: TS.Node | undefined },
  ): number => (node.body ? node.body.getStart() : node.getEnd());

  const isPublicMember = (member: TS.Node): boolean => {
    const name = (member as { name?: TS.Node }).name;
    if (name && ts.isPrivateIdentifier(name)) return false;
    const flags = ts.getCombinedModifierFlags(member as TS.Declaration);
    return (flags & ts.ModifierFlags.Private) === 0 && !isHidden(member);
  };

  const memberName = (member: TS.ClassElement | TS.TypeElement): string | undefined => {
    if (ts.isConstructorDeclaration(member)) return "constructor";
    const name = member.name;
    if (!name) return undefined;
    if (ts.isIdentifier(name) || ts.isStringLiteral(name) || ts.isNumericLiteral(name))
      return name.text;
    return undefined;
  };

  const addMembers = (
    owner: TS.ClassDeclaration | TS.InterfaceDeclaration,
    ownerId: string,
    ownerDoc: TS.Node,
  ): void => {
    const members = owner.members as TS.NodeArray<TS.ClassElement | TS.TypeElement>;
    const overloaded = new Set<string>();
    for (const member of members) {
      if ((ts.isMethodDeclaration(member) || ts.isConstructorDeclaration(member)) && !member.body) {
        const name = memberName(member);
        if (name) overloaded.add(name);
      }
    }
    for (const member of members) {
      const name = memberName(member);
      if (!name || !isPublicMember(member)) continue;
      const id = `${ownerId}.${name}`;
      const overrides = (ts.getCombinedModifierFlags(member) & ts.ModifierFlags.Override) !== 0;
      if (overrides && !jsDocOf(member)) continue; // inherits the base member's docs
      if (ts.isConstructorDeclaration(member)) {
        if (member.body && overloaded.has(name)) continue;
        const own = jsDocOf(member);
        declarations.push(
          describe(
            member,
            id,
            "constructor",
            signatureText(member, callableEnd(member)),
            {
              requiresDoc: false,
              params: paramsOf(member),
            },
            own ? member : ownerDoc,
          ),
        );
      } else if (ts.isMethodDeclaration(member) || ts.isMethodSignature(member)) {
        if (ts.isMethodDeclaration(member) && member.body && overloaded.has(name)) continue;
        declarations.push(
          describe(member, id, "method", signatureText(member, callableEnd(member)), {
            params: paramsOf(member),
          }),
        );
      } else if (ts.isGetAccessorDeclaration(member) || ts.isSetAccessorDeclaration(member)) {
        const sibling = declarations.find((d) => d.id === id && d.kind === "property");
        const decl = describe(member, id, "property", signatureText(member, callableEnd(member)));
        if (sibling) {
          // A get/set pair is one property: documented when either side is.
          sibling.signature = `${sibling.signature}\n${decl.signature}`;
          if (!sibling.doc && decl.doc)
            Object.assign(sibling, { doc: decl.doc, line: decl.line, column: decl.column });
        } else declarations.push(decl);
      } else if (ts.isPropertyDeclaration(member) || ts.isPropertySignature(member)) {
        const end =
          ts.isPropertyDeclaration(member) && member.initializer
            ? member.initializer.getFullStart()
            : member.getEnd();
        declarations.push(describe(member, id, "property", signatureText(member, end)));
      }
    }
  };

  const addDeclaration = (node: TS.Declaration, exportName: string): void => {
    if (seen.has(node) || !inProject(node) || isHidden(node)) return;
    seen.add(node);
    const declaredName = (node as { name?: TS.Node }).name;
    const id =
      exportName === "default" && declaredName && ts.isIdentifier(declaredName)
        ? declaredName.text
        : exportName;
    if (ts.isFunctionDeclaration(node)) {
      const symbol = node.name ? checker.getSymbolAtLocation(node.name) : undefined;
      const siblings = (symbol?.declarations ?? []).filter(ts.isFunctionDeclaration);
      if (node.body && siblings.some((s) => !s.body)) return; // the implementation of overloads
      declarations.push(
        describe(node, id, "function", signatureText(node, callableEnd(node)), {
          params: paramsOf(node),
        }),
      );
    } else if (ts.isClassDeclaration(node)) {
      declarations.push(describe(node, id, "class", signatureText(node, node.members.pos)));
      addMembers(node, id, node);
    } else if (ts.isInterfaceDeclaration(node)) {
      declarations.push(describe(node, id, "interface", signatureText(node, node.members.pos)));
      addMembers(node, id, node);
    } else if (ts.isTypeAliasDeclaration(node)) {
      declarations.push(describe(node, id, "type", signatureText(node, node.getEnd())));
    } else if (ts.isEnumDeclaration(node)) {
      declarations.push(describe(node, id, "enum", signatureText(node, node.members.pos)));
      for (const member of node.members) {
        if (isHidden(member)) continue;
        const name = member.name.getText();
        declarations.push(
          describe(member, `${id}.${name}`, "enum member", signatureText(member, member.getEnd())),
        );
      }
    } else if (ts.isVariableDeclaration(node)) {
      const init = node.initializer;
      const list = node.parent;
      const keyword =
        ts.isVariableDeclarationList(list) && list.flags & ts.NodeFlags.Const ? "const" : "let";
      const sf = node.getSourceFile();
      if (init && (ts.isArrowFunction(init) || ts.isFunctionExpression(init))) {
        const head = sf.text.slice(init.getStart(sf), init.body.getStart(sf));
        declarations.push(
          describe(
            node,
            id,
            "function",
            normalizeSignature(
              `${keyword} ${node.name.getText(sf)} = ${head.replace(/=>\s*$/, "=>")}`,
            ),
            {
              params: paramsOf(init),
            },
          ),
        );
      } else {
        const type = node.type ? `: ${node.type.getText(sf)}` : "";
        declarations.push(
          describe(
            node,
            id,
            "variable",
            normalizeSignature(`${keyword} ${node.name.getText(sf)}${type}`),
          ),
        );
      }
    } else if (ts.isModuleDeclaration(node)) {
      declarations.push(
        describe(node, id, "namespace", normalizeSignature(`namespace ${node.name.getText()}`)),
      );
    }
  };

  for (const entry of entries) {
    const sf = program.getSourceFile(entry);
    const moduleSymbol = sf ? checker.getSymbolAtLocation(sf) : undefined;
    if (!moduleSymbol) continue;
    for (const exported of checker.getExportsOfModule(moduleSymbol)) {
      const target =
        exported.flags & ts.SymbolFlags.Alias ? checker.getAliasedSymbol(exported) : exported;
      for (const node of target.declarations ?? []) addDeclaration(node, exported.name);
    }
  }
  declarations.sort(compareDeclarations);
  return { declarations, containers: [], aliases: [] };
}
