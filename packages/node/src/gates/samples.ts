import path from "node:path";
import type * as TS from "typescript";
import type { Finding } from "../findings.js";
import { samplesOf, type Sample } from "../markdown.js";
import { loadTypeScript, readCompilerOptions } from "../surface/typescript.js";
import type { GateContext } from "./context.js";

/** Block languages this package compiles, with the extension each gets. */
export const SAMPLE_EXTENSIONS: Readonly<Record<string, string>> = {
  ts: ".ts",
  typescript: ".ts",
  tsx: ".tsx",
  mts: ".mts",
  cts: ".cts",
  js: ".js",
  javascript: ".js",
  jsx: ".jsx",
  mjs: ".mjs",
  cjs: ".cjs",
};

/** Options that would make samples fail for reasons unrelated to their correctness. */
const SAMPLE_OPTIONS: TS.CompilerOptions = {
  noEmit: true,
  allowJs: true,
  checkJs: false,
  skipLibCheck: true,
  noUnusedLocals: false,
  noUnusedParameters: false,
  verbatimModuleSyntax: false,
  isolatedModules: false,
  declaration: false,
  declarationMap: false,
  composite: false,
  incremental: false,
};

interface VirtualFile {
  file: string;
  ext: string;
  sample: Sample;
  typed: boolean;
}

/**
 * DOC001 code-sample-compiles for TypeScript and JavaScript blocks. TypeScript blocks are type-checked with
 * the project's tsconfig; JavaScript blocks are checked for syntax. Each block, with the setup blocks before
 * it, is its own module next to its Markdown file, so relative imports resolve from there.
 */
export function runSamplesGate(ctx: GateContext): Finding[] {
  const files = new Map<string, VirtualFile>();
  for (const file of ctx.docs) {
    for (const sample of samplesOf(ctx.markdown(file), new Set(Object.keys(SAMPLE_EXTENSIONS)))) {
      const ext = SAMPLE_EXTENSIONS[sample.block.lang]!;
      const virtual = path.join(ctx.root, `${file}.${sample.block.line}.docs-gates${ext}`);
      files.set(virtual, { file, ext, sample, typed: /\.[cm]?tsx?$/.test(ext) });
    }
  }
  if (files.size === 0) return [];
  const ts = loadTypeScript(ctx.root);
  const options: TS.CompilerOptions = {
    ...readCompilerOptions(ts, ctx.root, ctx.config),
    ...SAMPLE_OPTIONS,
  };
  if (Object.keys(ctx.config.typescript.compilerOptions).length > 0) {
    const converted = ts.convertCompilerOptionsFromJson(
      ctx.config.typescript.compilerOptions,
      ctx.root,
    );
    Object.assign(options, converted.options, SAMPLE_OPTIONS);
  }
  delete options.rootDir;
  delete options.outDir;
  delete options.tsBuildInfoFile;
  const host = ts.createCompilerHost(options, true);
  const sourceOf = (virtual: VirtualFile): string => {
    const moduleMarker = /^\.c[jt]s$/.test(virtual.ext) ? "" : "\nexport {};\n";
    return `${virtual.sample.setup}${virtual.sample.block.code}${moduleMarker}`;
  };
  const getSourceFile = host.getSourceFile.bind(host);
  const fileExists = host.fileExists.bind(host);
  const readFile = host.readFile.bind(host);
  host.getSourceFile = (fileName, languageVersion, onError, shouldCreate) => {
    const virtual = files.get(path.resolve(fileName));
    return virtual
      ? ts.createSourceFile(fileName, sourceOf(virtual), languageVersion, true)
      : getSourceFile(fileName, languageVersion, onError, shouldCreate);
  };
  host.fileExists = (fileName) => files.has(path.resolve(fileName)) || fileExists(fileName);
  host.readFile = (fileName) => {
    const virtual = files.get(path.resolve(fileName));
    return virtual ? sourceOf(virtual) : readFile(fileName);
  };
  const program = ts.createProgram([...files.keys()], options, host);
  const findings: Finding[] = [];
  for (const [virtualPath, virtual] of files) {
    const sf = program.getSourceFile(virtualPath);
    if (!sf) continue;
    const diagnostics = virtual.typed
      ? [...program.getSyntacticDiagnostics(sf), ...program.getSemanticDiagnostics(sf)]
      : program.getSyntacticDiagnostics(sf);
    for (const diagnostic of diagnostics) {
      if (diagnostic.category !== ts.DiagnosticCategory.Error) continue;
      const pos = sf.getLineAndCharacterOfPosition(diagnostic.start ?? 0);
      const inBlock = pos.line - virtual.sample.setupLines;
      findings.push({
        file: virtual.file,
        line: virtual.sample.block.line + Math.max(0, inBlock),
        column: inBlock >= 0 ? pos.character + 1 : 1,
        code: "DOC001",
        message: `${virtual.sample.block.lang} sample does not compile${inBlock < 0 ? " (in its setup)" : ""}: TS${diagnostic.code} ${ts.flattenDiagnosticMessageText(diagnostic.messageText, " ")}`,
      });
    }
  }
  return findings;
}
