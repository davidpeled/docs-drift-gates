import { matchesAny } from "../glob.js";

/** A name a doc comment links to, such as `{@link Client.connect}`. */
export interface DocReference {
  /** The dotted name, without `()` or generics. */
  name: string;
  /** 1-based line. */
  line: number;
  /** 1-based column. */
  column: number;
}

/** A parameter name documented in a doc comment (`@param name`). */
export interface DocParam {
  /** The documented name. */
  name: string;
  /** 1-based line of the tag. */
  line: number;
}

/** One declaration of the public API. Overloads and accessor pairs are several declarations with one id. */
export interface ApiDeclaration {
  /** Dotted name: `connect`, `Client.connect`, `acme.billing.Invoice.total`. */
  id: string;
  /** `function`, `class`, `interface`, `type`, `enum`, `variable`, `method`, `property`, `constructor`, ... */
  kind: string;
  /** The signature without body, doc comment or formatting, as normalized by {@link normalizeSignature}. */
  signature: string;
  /** The doc comment, whitespace collapsed; undefined when the declaration has none. */
  doc?: string;
  /** File relative to the root. */
  file: string;
  /** 1-based line of the declaration's name. */
  line: number;
  /** 1-based column of the declaration's name. */
  column: number;
  /** Whether DOC003 requires a doc comment (constructors are covered by their type's). */
  requiresDoc: boolean;
  /** Parameter names of the signature, `null` for a destructured one; undefined for non-callables. */
  params?: (string | null)[];
  /** Parameter names the doc comment documents. */
  docParams: DocParam[];
  /** True when the doc comment inherits its text (`@inheritDoc`, `<inheritdoc/>`): params are not checked. */
  inheritsDoc: boolean;
  /** Names the doc comment links to. */
  references: DocReference[];
}

/** The public API of a codebase: its declarations and the names it defines. */
export interface Surface {
  /** Every declaration, sorted by id. */
  declarations: ApiDeclaration[];
  /** Ids of modules or namespaces, which hold members but are not declarations (Python modules). */
  containers: string[];
  /** Extra ids that name a declaration under another path (`acme.Invoice` re-exported from `acme.billing`). */
  aliases: string[];
}

/**
 * Normalizes a signature so formatting changes do not count as changes: whitespace runs become one space,
 * spaces inside brackets and before commas go, and trailing commas and semicolons are dropped.
 *
 * @param text - The declaration's text without body and doc comment.
 */
export function normalizeSignature(text: string): string {
  return text
    .replace(/\s+/g, " ")
    .replace(/([([<{]) /g, "$1")
    .replace(/ ([)\]>},])/g, "$1")
    .replace(/,([)\]>}])/g, "$1")
    .replace(/[;,]\s*$/, "")
    .trim();
}

/** Collapses the whitespace of a doc comment so re-wrapping it is not a change. */
export const normalizeDoc = (text: string): string => text.replace(/\s+/g, " ").trim();

/** Every dot-suffix of a dotted name: `a.b.c` gives `a.b.c`, `b.c` and `c`. */
export function suffixes(id: string): string[] {
  const parts = id.split(".");
  return parts.map((_, i) => parts.slice(i).join("."));
}

/** The names a surface defines, and the names that hold members, for resolving references. */
export interface NameIndex {
  /** Every dot-suffix of every id and alias. */
  names: Set<string>;
  /**
   * Names that hold members: every dot-suffix of a parent that is itself a declaration or alias (a type), and
   * the full id of any other parent or container (a module or namespace). Modules and namespaces only count by
   * their full name, so prose such as `config.timeout` is not read as a member of a module named `config`.
   */
  containers: Set<string>;
}

/** Builds the {@link NameIndex} of a surface. */
export function indexNames(surface: Surface): NameIndex {
  const names = new Set<string>();
  const containers = new Set<string>();
  const declared = new Set([...surface.declarations.map((d) => d.id), ...surface.aliases]);
  const ids = [...declared, ...surface.containers];
  for (const id of ids) {
    for (const name of suffixes(id)) names.add(name);
    const parts = id.split(".");
    for (let i = 1; i < parts.length; i++) {
      const parent = parts.slice(0, i).join(".");
      if (declared.has(parent)) for (const name of suffixes(parent)) containers.add(name);
      else containers.add(parent);
    }
  }
  for (const id of surface.containers) containers.add(id);
  return { names, containers };
}

/** A file name such as `README.md` or `App.csproj`, which looks like a dotted name but is not a symbol. */
const FILE_NAME =
  /\.(md|markdown|json|jsonc|ts|tsx|mts|cts|js|jsx|mjs|cjs|py|pyi|toml|cfg|ini|cs|csproj|fsproj|vbproj|props|targets|sln|slnx|yml|yaml|xml|html|css|txt|lock|sh|ps1|dll|exe|nupkg|whl)$/i;

/**
 * Turns the text of an inline code span or a doc link into a dotted reference: `Client.connect()`,
 * `new Client()`, `Client#connect` and `List<T>.add` give `Client.connect`, `Client`, `Client.connect` and
 * `List.add`. Returns undefined when the text is not a plain name, or is a file name (`index.ts`).
 */
export function toReference(text: string): string | undefined {
  if (FILE_NAME.test(text.trim())) return undefined;
  const cleaned = text
    .trim()
    .replace(/^new\s+/, "")
    .replace(/^[TMPFEN]:/, "")
    .replace(/#/g, ".")
    .replace(/(\{[^{}]*\}|<[^<>]*>)/g, "")
    .replace(/\([^()]*\)$/, "")
    .replace(/;$/, "");
  return /^[A-Za-z_$][\w$]*(\.[A-Za-z_$][\w$]*)*$/.test(cleaned) ? cleaned : undefined;
}

/**
 * Why `reference` is stale, or undefined when it is fine. It is stale when it names a member that its type
 * or module does not have, or a name that existed at the base and no longer does.
 */
export function staleReason(
  reference: string,
  head: NameIndex,
  base?: NameIndex,
): string | undefined {
  if (head.names.has(reference)) return undefined;
  const dot = reference.lastIndexOf(".");
  if (dot > 0 && head.containers.has(reference.slice(0, dot))) {
    return `\`${reference}\`: \`${reference.slice(0, dot)}\` has no member \`${reference.slice(dot + 1)}\``;
  }
  if (base?.names.has(reference)) return `\`${reference}\` was removed or renamed in this change`;
  return undefined;
}

/** Drops declarations whose id matches one of the `exclude` globs (over dotted ids). */
export function excludeIds(surface: Surface, exclude: readonly string[]): Surface {
  if (exclude.length === 0) return surface;
  const globs = exclude.map((glob) => glob.replace(/\./g, "/"));
  const keep = (id: string): boolean => !matchesAny(id.replace(/\./g, "/"), globs);
  return {
    declarations: surface.declarations.filter((d) => keep(d.id)),
    containers: surface.containers.filter(keep),
    aliases: surface.aliases.filter(keep),
  };
}

/** Orders declarations by id, then file, then line. */
export function compareDeclarations(a: ApiDeclaration, b: ApiDeclaration): number {
  const text = (x: string, y: string): number => (x < y ? -1 : x > y ? 1 : 0);
  return text(a.id, b.id) || text(a.file, b.file) || a.line - b.line;
}
