"""Extract the public API of Python packages: public functions, classes and their public members."""

from __future__ import annotations

import ast
import re
from pathlib import Path, PurePosixPath

from docs_drift_gates.config import GatesConfig
from docs_drift_gates.globs import find_files
from docs_drift_gates.surface.model import (
    ApiDeclaration,
    DocParam,
    DocReference,
    Surface,
    normalize_doc,
    normalize_signature,
)

SOURCE_EXCLUDE = ["**/tests/**", "**/test/**", "**/test_*.py", "**/*_test.py", "**/conftest.py"]

_GOOGLE = re.compile(
    r"^(\s*)(Args|Arguments|Parameters|Params|Keyword Args|Keyword Arguments|Other Parameters):\s*$"
)
_GOOGLE_ENTRY = re.compile(r"^\s*(\*{0,2}[A-Za-z_]\w*)\s*(\([^)]*\))?\s*:")
_NUMPY = re.compile(r"^(\s*)(Parameters|Other Parameters|Keyword Arguments)\s*$")
_DASHES = re.compile(r"^\s*-{3,}\s*$")
_NUMPY_ENTRY = re.compile(r"^\s*(\*{0,2}\w+(?:\s*,\s*\*{0,2}\w+)*)\s*(?::.*)?$")
_SPHINX = re.compile(r"^\s*:(?:param|parameter|arg|argument|key|keyword)\s+([^:]+):")
_ROLE = re.compile(r":(?:py:)?(?:func|class|meth|attr|mod|obj|exc|data|const):`~?\.?([\w.]+)(?:\(\))?`")
_CROSSREF = re.compile(r"\]\[([A-Za-z_][\w.]*)\]")


def parse_doc_params(raw: str, first_line: int) -> list[DocParam]:
    """The parameter names a docstring documents, in Google, NumPy or Sphinx style.

    Args:
        raw: The docstring as written (not cleaned), so lines map to the file.
        first_line: The file line of the docstring's first line.

    Returns:
        The documented names, without ``*`` or ``**``, with their lines.
    """
    lines = raw.split("\n")
    params: list[DocParam] = []

    def add(name: str, index: int) -> None:
        params.append(DocParam(name.strip().lstrip("*"), first_line + index))

    def indent(line: str) -> int:
        return len(line) - len(line.lstrip())

    for i, line in enumerate(lines):
        sphinx = _SPHINX.match(line)
        if sphinx:
            add(sphinx.group(1).split()[-1], i)
            continue
        google = _GOOGLE.match(line)
        if google:
            header = len(google.group(1))
            entry_indent = None
            for j in range(i + 1, len(lines)):
                current = lines[j]
                if not current.strip():
                    continue
                if indent(current) <= header:
                    break
                entry_indent = indent(current) if entry_indent is None else entry_indent
                entry = _GOOGLE_ENTRY.match(current)
                if indent(current) == entry_indent and entry:
                    add(entry.group(1), j)
            continue
        numpy = _NUMPY.match(line)
        if numpy and i + 1 < len(lines) and _DASHES.match(lines[i + 1]):
            header = len(numpy.group(1))
            for j in range(i + 2, len(lines)):
                current = lines[j]
                if not current.strip() or indent(current) != header:
                    continue
                if j + 1 < len(lines) and _DASHES.match(lines[j + 1]):
                    break
                entry = _NUMPY_ENTRY.match(current)
                if entry:
                    for name in entry.group(1).split(","):
                        add(name, j)
    return params


def _doc_node(node: ast.AST) -> ast.Constant | None:
    body = getattr(node, "body", None)
    first = body[0] if body else None
    if (
        isinstance(first, ast.Expr)
        and isinstance(first.value, ast.Constant)
        and isinstance(first.value.value, str)
    ):
        return first.value
    return None


def _decorator_names(node: ast.FunctionDef | ast.AsyncFunctionDef | ast.ClassDef) -> list[str]:
    return [ast.unparse(d) for d in node.decorator_list]


def _module_name(rel: str) -> str | None:
    parts = list(PurePosixPath(rel).with_suffix("").parts)
    if parts[-1] == "__init__":
        parts.pop()
    if not parts or any(p.startswith("_") for p in parts):
        return None
    return ".".join(parts)


class _Extractor:
    def __init__(self, file: str, source: str) -> None:
        self.file = file
        self.lines = source.split("\n")
        self.declarations: list[ApiDeclaration] = []

    def _column(self, node: ast.FunctionDef | ast.AsyncFunctionDef | ast.ClassDef) -> int:
        line = self.lines[node.lineno - 1] if node.lineno - 1 < len(self.lines) else ""
        index = line.find(node.name, node.col_offset)
        return index + 1 if index >= 0 else node.col_offset + 1

    def describe(
        self,
        node: ast.FunctionDef | ast.AsyncFunctionDef | ast.ClassDef,
        dotted: str,
        kind: str,
        signature: str,
        params: list[str | None] | None = None,
        doc_from: ast.AST | None = None,
        requires_doc: bool = True,
    ) -> ApiDeclaration:
        constant = _doc_node(doc_from or node)
        doc = None
        doc_params: list[DocParam] = []
        references: list[DocReference] = []
        if constant is not None and isinstance(constant.value, str) and constant.value.strip():
            raw = constant.value
            doc = normalize_doc(raw)
            doc_params = parse_doc_params(raw, constant.lineno)
            for number, text in enumerate(raw.split("\n")):
                for match in [*_ROLE.finditer(text), *_CROSSREF.finditer(text)]:
                    references.append(
                        DocReference(match.group(1), constant.lineno + number, match.start() + 1)
                    )
        return ApiDeclaration(
            id=dotted,
            kind=kind,
            signature=normalize_signature(signature),
            doc=doc,
            file=self.file,
            line=node.lineno,
            column=self._column(node),
            requires_doc=requires_doc,
            params=params,
            doc_params=doc_params,
            references=references,
        )

    def function(
        self, node: ast.FunctionDef | ast.AsyncFunctionDef, dotted: str, owner: ast.ClassDef | None
    ) -> None:
        decorators = _decorator_names(node)
        if any(d in ("overload", "typing.overload") for d in decorators):
            return
        if any(d.endswith((".setter", ".deleter")) for d in decorators):
            return
        prefix = "".join(f"@{d} " for d in decorators)
        keyword = "async def" if isinstance(node, ast.AsyncFunctionDef) else "def"
        returns = f" -> {ast.unparse(node.returns)}" if node.returns else ""
        signature = f"{prefix}{keyword} {node.name}({ast.unparse(node.args)}){returns}"
        args = node.args
        names: list[str | None] = [a.arg for a in [*args.posonlyargs, *args.args]]
        if owner is not None and "staticmethod" not in decorators and names:
            names.pop(0)
        if args.vararg:
            names.append(args.vararg.arg)
        names += [a.arg for a in args.kwonlyargs]
        if args.kwarg:
            names.append(args.kwarg.arg)
        is_property = any(
            d in ("property", "cached_property", "functools.cached_property") for d in decorators
        )
        if node.name == "__init__" and owner is not None:
            own = _doc_node(node) is not None
            self.declarations.append(
                self.describe(
                    node, dotted, "constructor", signature, names, None if own else owner, requires_doc=False
                )
            )
        elif is_property:
            self.declarations.append(self.describe(node, dotted, "property", signature))
        else:
            kind = "method" if owner is not None else "function"
            self.declarations.append(self.describe(node, dotted, kind, signature, names))

    def klass(self, node: ast.ClassDef, dotted: str) -> None:
        bases = [ast.unparse(b) for b in node.bases] + [ast.unparse(k) for k in node.keywords]
        prefix = "".join(f"@{d} " for d in _decorator_names(node))
        signature = f"{prefix}class {node.name}" + (f"({', '.join(bases)})" if bases else "")
        self.declarations.append(self.describe(node, dotted, "class", signature))
        for member in node.body:
            if isinstance(member, ast.FunctionDef | ast.AsyncFunctionDef):
                if member.name == "__init__" or not member.name.startswith("_"):
                    self.function(member, f"{dotted}.{member.name}", node)
            elif isinstance(member, ast.ClassDef) and not member.name.startswith("_"):
                self.klass(member, f"{dotted}.{member.name}")


def _import_target(module: str, is_package: bool, node: ast.ImportFrom) -> str:
    if node.level == 0:
        return node.module or ""
    parts = module.split(".") if is_package else module.split(".")[:-1]
    parts = parts[: len(parts) - (node.level - 1)] if node.level > 1 else parts
    return ".".join([*parts, *([node.module] if node.module else [])])


def _public_names(tree: ast.Module) -> set[str] | None:
    for node in tree.body:
        if (
            isinstance(node, ast.Assign)
            and any(isinstance(t, ast.Name) and t.id == "__all__" for t in node.targets)
            and isinstance(node.value, ast.List | ast.Tuple)
        ):
            return {
                e.value for e in node.value.elts if isinstance(e, ast.Constant) and isinstance(e.value, str)
            }
    return None


def extract_python_surface(root: Path, config: GatesConfig) -> Surface:
    """Extract the public API of the packages under ``config.python_roots``.

    A module is public when no part of its dotted name starts with ``_``; its public names are
    ``__all__`` when it is a literal list, else every name not starting with ``_``. Classes bring their
    public methods, properties and nested classes; ``__init__`` is checked against the class docstring
    when it has none of its own.

    Args:
        root: The folder the gates run in.
        config: The resolved config.

    Returns:
        The surface.
    """
    surface = Surface()
    pending: list[tuple[str, str]] = []
    for source_root in config.python_roots:
        base = (root / source_root).resolve()
        if not base.is_dir():
            continue
        for rel in find_files(base, ["**/*.py"], SOURCE_EXCLUDE):
            module = _module_name(rel)
            if module is None:
                continue
            path = base / rel
            try:
                source = path.read_text(encoding="utf-8")
                tree = ast.parse(source)
            except (SyntaxError, UnicodeDecodeError):
                continue
            file = path.relative_to(root.resolve()).as_posix()
            surface.containers.append(module)
            public = _public_names(tree)

            def is_public(name: str, public: set[str] | None = public) -> bool:
                return name in public if public is not None else not name.startswith("_")

            extractor = _Extractor(file, source)
            top_package = module.split(".")[0]
            for node in tree.body:
                if isinstance(node, ast.FunctionDef | ast.AsyncFunctionDef) and is_public(node.name):
                    extractor.function(node, f"{module}.{node.name}", None)
                elif isinstance(node, ast.ClassDef) and is_public(node.name):
                    extractor.klass(node, f"{module}.{node.name}")
                elif isinstance(node, ast.ImportFrom) and (
                    node.level > 0 or (node.module or "").split(".")[0] == top_package
                ):
                    target = _import_target(module, rel.endswith("__init__.py"), node)
                    for alias in node.names:
                        name = alias.asname or alias.name
                        if alias.name != "*" and is_public(name):
                            pending.append((f"{module}.{name}", f"{target}.{alias.name}"))
            surface.declarations.extend(extractor.declarations)
    surface.declarations.sort(key=lambda d: (d.id, d.file, d.line))
    ids = [d.id for d in surface.declarations]
    for alias_id, target in pending:
        surface.aliases.append(alias_id)
        prefix = f"{target}."
        surface.aliases.extend(alias_id + i[len(target) :] for i in ids if i.startswith(prefix))
    surface.aliases = sorted(set(surface.aliases))
    return surface
