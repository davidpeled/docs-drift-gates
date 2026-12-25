"""Unit tests for the helpers behind the gates."""

from __future__ import annotations

import json
import subprocess
from pathlib import Path

import pytest

from docs_drift_gates import RULES, ConfigError, Finding, find_rule, format_findings, load_config, run_gates
from docs_drift_gates.cli import main
from docs_drift_gates.config import resolve_config
from docs_drift_gates.findings import sort_findings
from docs_drift_gates.gates.changelog import find_changelog, read_manifest_version
from docs_drift_gates.gates.commands import normalize_output, output_matches
from docs_drift_gates.gates.owners import compile_owners_pattern, owners_pattern_matches, parse_codeowners
from docs_drift_gates.gates.samples import pycon_to_source
from docs_drift_gates.globs import find_files, glob_to_regex, matches_any
from docs_drift_gates.markdown import parse_markdown, samples_of
from docs_drift_gates.runner import extract_surface
from docs_drift_gates.snapshot import diff_snapshots, serialize_snapshot, to_snapshot
from docs_drift_gates.surface.model import (
    ApiDeclaration,
    Surface,
    exclude_ids,
    index_names,
    normalize_signature,
    stale_reason,
    to_reference,
)
from docs_drift_gates.surface.python import parse_doc_params


def write(root: Path, files: dict[str, str]) -> Path:
    for name, text in files.items():
        path = root / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text, encoding="utf-8")
    return root


def test_rules() -> None:
    assert [r.code for r in RULES] == [f"DOC00{i}" for i in range(1, 10)]
    assert [r.code for r in RULES if r.default_severity == "off"] == ["DOC009"]
    assert find_rule("doc-params-match") is RULES[3]
    assert find_rule("doc004") is RULES[3]
    assert find_rule("nope") is None


def test_rules_match_the_typescript_package() -> None:
    source = (Path(__file__).resolve().parents[2] / "node" / "src" / "rules.ts").read_text(encoding="utf-8")
    for rule in RULES:
        assert f'code: "{rule.code}",\n    name: "{rule.name}",\n    gate: "{rule.gate}"' in source


def test_globs(tmp_path: Path) -> None:
    assert glob_to_regex("**/*.md").match("README.md")
    assert glob_to_regex("**/*.md").match("docs/a/b.md")
    assert not glob_to_regex("docs/*.md").match("docs/a/b.md")
    assert glob_to_regex("src/**").match("src/a/b.py")
    assert glob_to_regex("./a?.txt").match("ab.txt")
    assert matches_any("x.cs", ["**/*.py", "*.cs"])
    write(tmp_path, {"a.md": "", "node_modules/b.md": "", "docs/c.md": "", "docs/CHANGELOG.md": ""})
    assert find_files(tmp_path, ["**/*.md"], ["**/CHANGELOG.md"]) == ["a.md", "docs/c.md"]


def test_config_defaults_and_sources(tmp_path: Path) -> None:
    config = load_config(tmp_path)
    assert config.docs == ["**/*.md"]
    assert config.python_roots == ["."]
    write(tmp_path, {"pyproject.toml": '[tool.docs-gates]\ndocs = ["README.md"]\n', "src/x.py": ""})
    config = load_config(tmp_path)
    assert config.docs == ["README.md"]
    assert config.python_roots == ["src"]
    write(tmp_path, {"pyproject.toml": "not = [toml"})
    assert load_config(tmp_path).docs == ["**/*.md"]
    write(
        tmp_path,
        {
            "docs-gates.json": json.dumps(
                {
                    "rules": {"doc-params-match": "warn"},
                    "commands": {"timeout": 5, "container": "python:3.14", "shell": "sh"},
                    "api": {"requireParams": True, "exclude": ["acme.internal.*"]},
                    "drift": {"ignoreReferences": ["foo"]},
                    "packages": [
                        {"manifest": "pyproject.toml"},
                        {"manifest": "x/pyproject.toml", "changelog": "x/H.md"},
                    ],
                    "python": {"roots": ["lib"], "samples": "run"},
                }
            )
        },
    )
    config = load_config(tmp_path)
    assert config.rules == {"DOC004": "warn"}
    assert (config.commands_timeout, config.commands_shell, config.commands_container) == (
        5,
        "sh",
        "python:3.14",
    )
    assert config.packages is not None
    assert config.packages[1].changelog == "x/H.md"
    assert config.python_samples == "run"


@pytest.mark.parametrize(
    "raw",
    [
        {"rules": {"nope": "error"}},
        {"rules": {"DOC001": "loud"}},
        {"docs": "README.md"},
        {"commands": []},
        {"commands": {"timeout": -1}},
        {"commands": {"timeout": True}},
        {"packages": {}},
        {"packages": [{}]},
        {"python": {"samples": "maybe"}},
        {"owners": []},
        {"owners": {"exclude": "vendor/**"}},
    ],
)
def test_bad_configs(raw: dict[str, object], tmp_path: Path) -> None:
    with pytest.raises(ConfigError):
        resolve_config(raw, tmp_path)


def test_bad_config_files(tmp_path: Path) -> None:
    write(tmp_path, {"docs-gates.json": "{oops"})
    with pytest.raises(ConfigError):
        load_config(tmp_path)
    write(tmp_path, {"docs-gates.json": "[]"})
    with pytest.raises(ConfigError, match="JSON object"):
        load_config(tmp_path)


def test_markdown() -> None:
    doc = parse_markdown(
        "\r\n".join(
            [
                "Text with `inline` and ``double `tick` code`` and `unclosed",
                "<!-- a comment with `code` -->",
                "<!--",
                "multi-line comment `hidden`",
                "-->",
                '~~~{.python linenums=1 title="x" test}',
                "print(1)",
                "~~~",
                "```",
                "no language",
                "```",
                "<!-- docs-gates: skip -->",
                "",
                "```ts ignore",
                "x",
                "```",
                "<!-- setup ts",
                "const a = 1;",
                "-->",
                "```ts",
                "a;",
                "````",
                "trailing",
            ]
        )
    )
    assert [s.text for s in doc.spans] == ["inline", "double `tick` code"]
    assert [b.lang for b in doc.blocks] == ["python", "", "ts", "ts", "ts"]
    assert doc.blocks[0].attrs == {"linenums": "1", "title": "x"}
    assert "test" in doc.blocks[0].flags
    assert doc.blocks[2].skip
    assert doc.blocks[3].hidden
    assert doc.blocks[4].code == "a;"
    samples = samples_of(doc, {"ts"})
    assert len(samples) == 1
    assert samples[0].setup == "const a = 1;\n"
    assert samples[0].setup_lines == 1


def test_pycon() -> None:
    assert pycon_to_source(">>> x = 1\n1\n>>>\n... y") == "x = 1\n\n\ny"


def test_output_matching() -> None:
    assert normalize_output("\x1b[31mred\x1b[0m  \r\n\n") == "red"
    assert output_matches("a\nb\nc", "a\n...\nc", False)
    assert output_matches("a\nc", "a\n...\nc", False)
    assert not output_matches("a\nb", "a\n...\nc", False)
    assert output_matches("start\na\nb\nc\nend", "a\n...\nc", True)
    assert not output_matches("start\na\nb\nend", "a\n...\nc", True)
    assert not output_matches("a\nb", "a", False)
    assert output_matches("x a y", "a", True)


def test_command_failures(tmp_path: Path) -> None:
    write(tmp_path, {"README.md": "```bash test timeout=1\nsleep 5\n```\n", "docs-gates.json": "{}"})
    assert "did not finish within 1s" in run_gates(tmp_path, gates=["commands"]).findings[0].message
    write(
        tmp_path,
        {
            "docs-gates.json": '{"commands": {"shell": "no-such-shell"}}',
            "README.md": "```bash test\ntrue\n```\n",
        },
    )
    assert "cannot run no-such-shell" in run_gates(tmp_path, gates=["commands"]).findings[0].message
    found = run_gates(
        tmp_path,
        gates=["commands"],
        container="img",
        config=resolve_config({"commands": {"shell": "sh"}}, tmp_path),
    )
    assert (
        found.findings == [] or "docker" in found.findings[0].message or "exited" in found.findings[0].message
    )


def test_manifest_versions(tmp_path: Path) -> None:
    assert read_manifest_version("package.json", '{"version":"1.0.0"}') is not None
    assert read_manifest_version("package.json", "{}") is None
    assert read_manifest_version("package.json", "[1]") is None
    assert read_manifest_version("package.json", "nope") is None
    poetry = read_manifest_version("pyproject.toml", '[tool.poetry]\nversion = "2.0.0"\n')
    assert poetry is not None
    assert (poetry.version, poetry.line) == ("2.0.0", 2)
    assert read_manifest_version("pyproject.toml", '[tool.other]\nversion = "2.0.0"\n') is None
    suffixed = read_manifest_version(
        "A.csproj", "<VersionPrefix>1.0.0</VersionPrefix><VersionSuffix>rc.1</VersionSuffix>"
    )
    assert suffixed is not None
    assert suffixed.version == "1.0.0-rc.1"
    package_version = read_manifest_version("A.csproj", "<PackageVersion>3.0.0</PackageVersion>")
    assert package_version is not None
    assert package_version.version == "3.0.0"
    assert read_manifest_version("A.csproj", "<Project/>") is None
    write(tmp_path, {"CHANGES.md": "", "a/b/x.txt": ""})
    assert find_changelog(tmp_path, "a/b") == "CHANGES.md"
    assert find_changelog(tmp_path / "a", "") is None
    write(tmp_path, {"docs-gates.json": '{"packages": [{"manifest": "missing/pyproject.toml"}]}'})
    assert "does not exist" in run_gates(tmp_path, gates=["changelog"]).findings[0].message


def test_findings_format() -> None:
    findings = [
        Finding("b.md", 1, 1, "DOC001", "x"),
        Finding("a.md", 2, 1, "DOC004", "50% done\nnext", "warn"),
        Finding("a.md", 2, 1, "DOC003", "y"),
    ]
    ordered = sort_findings(findings)
    assert [f.code for f in ordered] == ["DOC003", "DOC004", "DOC001"]
    assert "a.md:2:1: warning DOC004 doc-params-match: 50% done" in format_findings(ordered, "text")
    assert (
        "::warning file=a.md,line=2,col=1,title=DOC004 doc-params-match::50%25 done%0Anext"
        in format_findings(ordered, "github")
    )
    assert json.loads(format_findings(ordered, "json"))[0]["rule"] == "public-api-documented"


def _decl(dotted: str) -> ApiDeclaration:
    return ApiDeclaration(dotted, "x", "", None, "", 1, 1)


def test_surface_model() -> None:
    assert normalize_signature("f(\n  a: int,\n  b: str,\n) -> None;") == "f(a: int, b: str) -> None"
    assert to_reference("new Client()") == "Client"
    assert to_reference("Client#connect") == "Client.connect"
    assert to_reference("M:Acme.Client.Connect(System.String)") == "Acme.Client.Connect"
    assert to_reference("List<T>.add") == "List.add"
    assert to_reference("pip install") is None
    assert to_reference("README.md") is None
    assert to_reference("App.csproj") is None
    surface = Surface([_decl("Client.connect"), _decl("add")], ["acme.billing"], ["acme.add"])
    head = index_names(surface)
    assert stale_reason("Client.connect", head) is None
    assert "has no member" in (stale_reason("Client.nope", head) or "")
    assert "has no member" in (stale_reason("acme.billing.nope", head) or "")
    # A module only counts as a container by its full name, so prose such as `billing.nope` is left alone.
    assert stale_reason("billing.nope", head) is None
    assert stale_reason("acme.add", head) is None
    assert "removed" in (stale_reason("old", head, index_names(Surface([], [], ["old"]))) or "")
    assert stale_reason("unknown", head) is None
    assert [d.id for d in exclude_ids(surface, ["Client.*"]).declarations] == ["add"]
    assert exclude_ids(surface, []) is surface


def test_doc_params_styles() -> None:
    google = '"""Do.\n\n    Args:\n        a (int): A.\n            More about a.\n        *rest: More.\n\n    Returns:\n        x\n    """'
    assert [p.name for p in parse_doc_params(google, 1)] == ["a", "rest"]
    numpy = "Do.\n\nParameters\n----------\na, b : int\n    Both.\n\nReturns\n-------\nint\n"
    assert [(p.name, p.line) for p in parse_doc_params(numpy, 10)] == [("a", 14), ("b", 14)]
    assert [p.name for p in parse_doc_params(":param x: X.\n:keyword str y: Y.", 1)] == ["x", "y"]


def test_python_surface(tmp_path: Path) -> None:
    write(
        tmp_path,
        {
            "src/acme/__init__.py": '"""Acme."""\nfrom .billing import Invoice as Bill\nfrom os import path\n',
            "src/acme/billing.py": (
                '"""Billing."""\nimport typing\n\n\nclass Invoice:\n    """An invoice."""\n\n'
                "    class Line:\n        pass\n\n"
                "    @typing.overload\n    def total(self) -> int: ...\n"
                '    async def total(self) -> int:\n        """Total. See [x][acme.billing.Invoice]."""\n        return 1\n\n'
                "    @property\n    def size(self) -> int:\n        return 1\n\n"
                "    @size.setter\n    def size(self, value: int) -> None:\n        pass\n\n"
                "    def __repr__(self) -> str:\n        return ''\n"
            ),
            "src/acme/broken.py": "def (:\n",
            "src/acme/sub/deep.py": "from ..billing import Invoice\nfrom . import x\n",
        },
    )
    surface = extract_surface(tmp_path)
    ids = [d.id for d in surface.declarations]
    assert ids == [
        "acme.billing.Invoice",
        "acme.billing.Invoice.Line",
        "acme.billing.Invoice.size",
        "acme.billing.Invoice.total",
    ]
    assert "acme.Bill.total" in surface.aliases
    assert "acme.path" not in surface.aliases
    total = next(d for d in surface.declarations if d.id.endswith("total"))
    assert total.signature == "async def total(self) -> int"
    assert total.references[0].name == "acme.billing.Invoice"
    snapshot = to_snapshot(surface)
    assert serialize_snapshot(snapshot).endswith("]\n")
    assert diff_snapshots(snapshot, snapshot) == []
    assert diff_snapshots([], snapshot[:1])[0].startswith("+ ")


def test_parse_codeowners() -> None:
    entries = parse_codeowners("# c\n\n*.md @a @b # docs\r\n\\#x.txt @c\n/gen/\n")
    assert [(e.pattern, e.owners, e.line) for e in entries] == [
        ("*.md", ("@a", "@b"), 3),
        ("#x.txt", ("@c",), 4),
        ("/gen/", (), 5),
    ]


@pytest.mark.parametrize(
    ("pattern", "file", "matches"),
    [
        ("*", "a/b/c.ts", True),
        ("*.js", "src/a.js", True),
        ("/*.js", "src/a.js", False),
        ("/*.js", "a.js", True),
        ("docs", "src/docs/a.md", True),
        ("docs/", "docs", False),
        ("docs/", "x/docs/a.md", True),
        ("/docs/", "x/docs/a.md", False),
        ("src/docs", "x/src/docs/a.md", False),
        ("apps/*", "apps/web/a.ts", True),
        ("apps/*.ts", "apps/web/a.ts", False),
        ("**/logs", "a/b/logs/x", True),
        ("a/**/b.ts", "a/b.ts", True),
        ("a/**/b.ts", "a/x/y/b.ts", True),
        ("a/**", "a/x/y.ts", True),
        ("a/**", "a", False),
        ("**", "x/y", True),
        ("x***.ts", "x1.ts", True),
        ("?.ts", "ab.ts", False),
        ("f(1).txt", "f(1).txt", True),
        ("/", "a", False),
    ],
)
def test_owners_patterns(pattern: str, file: str, matches: bool) -> None:
    assert owners_pattern_matches(compile_owners_pattern(pattern), file) is matches


def test_owners_gate(tmp_path: Path) -> None:
    write(tmp_path / "off", {"a.txt": ""})
    assert run_gates(tmp_path / "off", gates=["owners"]).findings == []
    missing = tmp_path / "missing"
    write(
        missing, {"docs-gates.json": json.dumps({"rules": {"DOC009": "error"}, "owners": {"file": "OWNERS"}})}
    )
    result = run_gates(missing, gates=["owners"])
    assert [f"{f.file} {f.message}" for f in result.findings] == [
        "OWNERS the CODEOWNERS file OWNERS does not exist"
    ]
    assert result.errors == 1
    repo = tmp_path / "repo"
    write(
        repo,
        {
            ".gitignore": "*.log\n",
            "pkg/CODEOWNERS": "*.ts @a\n",
            "pkg/a.ts": "",
            "pkg/b.txt": "",
            "pkg/c.log": "",
            "docs-gates.json": "{}",
            "pkg/docs-gates.json": json.dumps(
                {"rules": {"DOC009": "warn"}, "owners": {"exclude": ["docs-gates.json"]}}
            ),
        },
    )
    subprocess.run(["git", "init", "-q"], cwd=repo, check=True)
    result = run_gates(repo / "pkg", gates=["owners"])
    assert [f"{f.file} {f.severity}" for f in result.findings] == ["CODEOWNERS warn", "b.txt warn"]
    assert result.errors == 0


def test_base_handling(tmp_path: Path) -> None:
    subprocess.run(["git", "init", "-q"], cwd=tmp_path, check=True)
    with pytest.raises(ValueError, match="merge base"):
        run_gates(tmp_path, "no-such-ref", ["changelog"])
    assert run_gates(tmp_path, "no-such-ref", ["samples", "api"]).findings == []
    assert "DOC007 need --base" in run_gates(tmp_path, gates=["changelog"]).notes[0]


def test_sample_modes(tmp_path: Path) -> None:
    write(
        tmp_path,
        {
            "README.md": (
                "<!-- setup python\nimport sys\n-->\n\n```python\nx: int = 'no'\n```\n\n"
                "```python\nraise SystemExit(3)\n```\n\n"
                "```python\nraise ValueError('boom')\n```\n"
            ),
            "loop/README.md": "```python\nwhile True: pass\n```\n",
        },
    )
    # A generous timeout for the blocks that finish, so a busy machine does not turn them into timeouts.
    run_config = resolve_config(
        {"python": {"samples": "run"}, "commands": {"timeout": 60}, "exclude": ["loop/**"]}, tmp_path
    )
    messages = [f.message for f in run_gates(tmp_path, gates=["samples"], config=run_config).findings]
    assert any("exit 3" in m for m in messages)
    assert any("ValueError: boom" in m for m in messages)
    loop_config = resolve_config(
        {"python": {"samples": "run"}, "commands": {"timeout": 1}}, tmp_path / "loop"
    )
    messages = [
        f.message for f in run_gates(tmp_path / "loop", gates=["samples"], config=loop_config).findings
    ]
    assert any("did not finish" in m for m in messages)
    mypy_config = resolve_config({"python": {"samples": "mypy"}}, tmp_path)
    found = run_gates(tmp_path, gates=["samples"], config=mypy_config).findings
    assert [(f.line, "mypy" in f.message) for f in found] == [(6, True)]


def test_cli(tmp_path: Path, capsys: pytest.CaptureFixture[str], monkeypatch: pytest.MonkeyPatch) -> None:
    write(tmp_path, {"README.md": "```python\ndef f(:\n```\n"})
    root = str(tmp_path)
    monkeypatch.delenv("GITHUB_BASE_REF", raising=False)
    monkeypatch.delenv("DOCS_GATES_BASE", raising=False)
    assert main(["list-rules"]) == 0
    assert "DOC009" in capsys.readouterr().out
    assert main(["owners", "--root", root]) == 0
    assert "DOC009 is off" in capsys.readouterr().err
    assert main(["samples", "--root", root, "--format", "github"]) == 1
    assert "::error file=README.md,line=2" in capsys.readouterr().out
    assert main(["changelog", "--root", root, "--format", "json"]) == 0
    assert capsys.readouterr().out.strip() == "[]"
    assert main(["surface", "--root", root, "--out", "api.json"]) == 0
    assert main(["surface", "--root", root, "--check", "api.json"]) == 0
    write(tmp_path, {"src/m.py": "def f():\n    pass\n"})
    assert main(["surface", "--root", root, "--check", "api.json"]) == 1
    assert main(["surface", "--root", root]) == 0
    assert '"id": "m.f"' in capsys.readouterr().out
    monkeypatch.setenv("GITHUB_BASE_REF", "main")
    assert main(["check", "--root", root]) == 2
    monkeypatch.delenv("GITHUB_BASE_REF")
    write(tmp_path, {"docs-gates.json": "{bad"})
    assert main(["check", "--root", root]) == 2
    with pytest.raises(SystemExit):
        main(["--version"])
