"""What every gate gets."""

from __future__ import annotations

from dataclasses import dataclass, field
from pathlib import Path

from docs_drift_gates.config import GatesConfig
from docs_drift_gates.git import BaseInfo
from docs_drift_gates.globs import find_files
from docs_drift_gates.markdown import MarkdownDoc, parse_markdown


@dataclass
class GateContext:
    """The root, the config, the base (when given) and the Markdown files of a run.

    Attributes:
        root: Absolute path of the folder the gates run in.
        config: The resolved config.
        base: The base to compare with, or None.
        docs: Markdown files the gates read, relative to the root.
    """

    root: Path
    config: GatesConfig
    base: BaseInfo | None = None
    docs: list[str] = field(default_factory=list)
    _parsed: dict[str, MarkdownDoc] = field(default_factory=dict)

    @classmethod
    def create(cls, root: Path, config: GatesConfig, base: BaseInfo | None = None) -> GateContext:
        """Build the context of a run.

        Args:
            root: The folder the gates run in.
            config: The resolved config.
            base: The base, or None.

        Returns:
            The context, with the Markdown files listed.
        """
        return cls(root, config, base, find_files(root, config.docs, config.exclude))

    def read(self, file: str) -> str:
        """Read a file relative to the root.

        Args:
            file: Relative path.

        Returns:
            Its text.
        """
        return (self.root / file).read_text(encoding="utf-8")

    def markdown(self, file: str) -> MarkdownDoc:
        """Parse a Markdown file relative to the root, cached.

        Args:
            file: Relative path.

        Returns:
            The parsed document.
        """
        if file not in self._parsed:
            self._parsed[file] = parse_markdown(self.read(file))
        return self._parsed[file]
