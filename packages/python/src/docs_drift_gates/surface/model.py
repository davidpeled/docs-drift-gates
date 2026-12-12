"""The language-neutral model of a public API, shared in meaning with the other packages."""

from __future__ import annotations

import re
from dataclasses import dataclass, field

from docs_drift_gates.globs import matches_any


@dataclass
class DocReference:
    """A name a doc comment links to, such as ``:func:`acme.charge```.

    Attributes:
        name: The dotted name, without ``()`` or generics.
        line: 1-based line.
        column: 1-based column.
    """

    name: str
    line: int
    column: int


@dataclass
class DocParam:
    """A parameter name a doc comment documents.

    Attributes:
        name: The documented name, without ``*`` or ``**``.
        line: 1-based line of the entry.
    """

    name: str
    line: int


@dataclass
class ApiDeclaration:
    """One declaration of the public API.

    Attributes:
        id: Dotted name, such as ``acme.billing.Invoice.total``.
        kind: ``function``, ``class``, ``method``, ``property``, ``constructor``, ...
        signature: The signature without body or docstring, normalized.
        doc: The docstring, whitespace collapsed; None when there is none.
        file: File relative to the root.
        line: 1-based line of the declaration's name.
        column: 1-based column of the declaration's name.
        requires_doc: Whether DOC003 requires a docstring (constructors are covered by their class).
        params: Parameter names of the signature; None for non-callables.
        doc_params: Parameter names the docstring documents.
        inherits_doc: True when the doc inherits its text: params are not checked.
        references: Names the docstring links to.
    """

    id: str
    kind: str
    signature: str
    doc: str | None
    file: str
    line: int
    column: int
    requires_doc: bool = True
    params: list[str | None] | None = None
    doc_params: list[DocParam] = field(default_factory=list)
    inherits_doc: bool = False
    references: list[DocReference] = field(default_factory=list)


@dataclass
class Surface:
    """The public API of a codebase.

    Attributes:
        declarations: Every declaration, sorted by id.
        containers: Ids of modules, which hold members but are not declarations.
        aliases: Extra ids that name a declaration under another path (re-exports).
    """

    declarations: list[ApiDeclaration] = field(default_factory=list)
    containers: list[str] = field(default_factory=list)
    aliases: list[str] = field(default_factory=list)


def normalize_signature(text: str) -> str:
    """Normalize a signature so formatting changes do not count as changes.

    Args:
        text: The declaration's text without body and docstring.

    Returns:
        The text with whitespace runs collapsed, no spaces inside brackets or before commas, and no
        trailing commas or semicolons.
    """
    text = re.sub(r"\s+", " ", text)
    text = re.sub(r"([(\[<{]) ", r"\1", text)
    text = re.sub(r" ([)\]>},])", r"\1", text)
    text = re.sub(r",([)\]>}])", r"\1", text)
    text = re.sub(r"[;,]\s*$", "", text)
    return text.strip()


def normalize_doc(text: str) -> str:
    """Collapse the whitespace of a doc comment so re-wrapping it is not a change.

    Args:
        text: The doc comment.

    Returns:
        The normalized text.
    """
    return re.sub(r"\s+", " ", text).strip()


def suffixes(dotted: str) -> list[str]:
    """Every dot-suffix of a dotted name: ``a.b.c`` gives ``a.b.c``, ``b.c`` and ``c``.

    Args:
        dotted: The name.

    Returns:
        The suffixes, longest first.
    """
    parts = dotted.split(".")
    return [".".join(parts[i:]) for i in range(len(parts))]


@dataclass
class NameIndex:
    """The names a surface defines, and the names that hold members.

    Attributes:
        names: Every dot-suffix of every id and alias.
        containers: Names that hold members: every dot-suffix of a parent that is itself a declaration
            or alias (a class), and the full id of any other parent or container (a module). Modules only
            count by their full name, so prose such as ``config.timeout`` is not read as a member of a
            module ``config``.
    """

    names: set[str]
    containers: set[str]


def index_names(surface: Surface) -> NameIndex:
    """Build the name index of a surface.

    Args:
        surface: The surface.

    Returns:
        Its index.
    """
    names: set[str] = set()
    containers: set[str] = set()
    declared = {*(d.id for d in surface.declarations), *surface.aliases}
    for dotted in [*declared, *surface.containers]:
        names.update(suffixes(dotted))
        parts = dotted.split(".")
        for i in range(1, len(parts)):
            parent = ".".join(parts[:i])
            if parent in declared:
                containers.update(suffixes(parent))
            else:
                containers.add(parent)
    containers.update(surface.containers)
    return NameIndex(names, containers)


_NAME = re.compile(r"^[A-Za-z_$][\w$]*(\.[A-Za-z_$][\w$]*)*$")
# A file name such as ``README.md`` or ``App.csproj``, which looks like a dotted name but is not a symbol.
_FILE_NAME = re.compile(
    r"\.(md|markdown|json|jsonc|ts|tsx|mts|cts|js|jsx|mjs|cjs|py|pyi|toml|cfg|ini|cs|csproj|fsproj|vbproj"
    r"|props|targets|sln|slnx|yml|yaml|xml|html|css|txt|lock|sh|ps1|dll|exe|nupkg|whl)$",
    re.IGNORECASE,
)


def to_reference(text: str) -> str | None:
    """Turn inline code or a doc link into a dotted reference.

    ``Client.connect()``, ``new Client()``, ``Client#connect`` and ``List<T>.add`` give
    ``Client.connect``, ``Client``, ``Client.connect`` and ``List.add``.

    Args:
        text: The text of the span or link.

    Returns:
        The reference, or None when the text is not a plain name, or is a file name (``index.ts``).
    """
    if _FILE_NAME.search(text.strip()):
        return None
    cleaned = re.sub(r"^new\s+", "", text.strip())
    cleaned = re.sub(r"^[TMPFEN]:", "", cleaned).replace("#", ".")
    cleaned = re.sub(r"(\{[^{}]*\}|<[^<>]*>)", "", cleaned)
    cleaned = re.sub(r"\([^()]*\)$", "", cleaned)
    cleaned = re.sub(r";$", "", cleaned)
    return cleaned if _NAME.match(cleaned) else None


def stale_reason(reference: str, head: NameIndex, base: NameIndex | None = None) -> str | None:
    """Why a reference is stale, or None when it is fine.

    It is stale when it names a member its type or module does not have, or a name that existed at the
    base and no longer does.

    Args:
        reference: The dotted reference.
        head: Names at HEAD.
        base: Names at the base, when there is one.

    Returns:
        The reason, or None.
    """
    if reference in head.names:
        return None
    dot = reference.rfind(".")
    if dot > 0 and reference[:dot] in head.containers:
        return f"`{reference}`: `{reference[:dot]}` has no member `{reference[dot + 1 :]}`"
    if base is not None and reference in base.names:
        return f"`{reference}` was removed or renamed in this change"
    return None


def exclude_ids(surface: Surface, exclude: list[str]) -> Surface:
    """Drop declarations whose id matches one of the globs (over dotted ids).

    Args:
        surface: The surface.
        exclude: Globs such as ``acme.internal.*``.

    Returns:
        The surface without them.
    """
    if not exclude:
        return surface
    globs = [g.replace(".", "/") for g in exclude]

    def keep(dotted: str) -> bool:
        return not matches_any(dotted.replace(".", "/"), globs)

    return Surface(
        [d for d in surface.declarations if keep(d.id)],
        [c for c in surface.containers if keep(c)],
        [a for a in surface.aliases if keep(a)],
    )
