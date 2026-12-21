# docs-drift-gates

CI gates that keep Python docs honest. They fail a build when:

- a code sample in a Markdown file no longer compiles (DOC001),
- a README command tagged `test` fails or prints something else (DOC002),
- a public module, class or function has no docstring (DOC003), or its documented parameters do not match the
  signature (DOC004),
- a pull request changes a public signature but not its docs (DOC005), or the docs reference a symbol that no
  longer exists (DOC006),
- a version bump comes without a changelog entry (DOC007), or the changelog has no heading for the current version
  (DOC008),
- a file has no owner in CODEOWNERS (DOC009), once you turn that rule on.

The same rules, config file and CLI are available for [TypeScript](../node/README.md) and
[C#](../dotnet/README.md), so a polyglot repository gets one set of gates.

## Install

```bash
uv add --dev docs-drift-gates           # or: pip install docs-drift-gates
uv add --dev "docs-drift-gates[mypy]"   # to type-check samples with mypy
```

Python 3.11 or newer. No runtime dependencies.

## Use

```bash
docs-gates check                     # samples, api, drift, changelog
docs-gates check --base origin/main  # also DOC005 and DOC007, which compare with a base
docs-gates commands --container python:3.13
```

`python -m docs_drift_gates` works too. On a GitHub pull request the base defaults to `origin/$GITHUB_BASE_REF`,
and `--format github` turns findings into annotations on the diff. See [CI recipes](../../docs/ci.md).

Try it on the API fixture in this repository:

```bash test exit=1
PYTHONPATH=packages/python/src python3 -m docs_drift_gates api --root conformance/api/python/files
```

```output contains
src/acme/billing.py:26:1: error DOC004 doc-params-match: the doc comment of `acme.billing.Client.send` documents parameter `invoice_id`, which the signature does not have (parameters: id, retries)
...
docs-gates: api: 10 error(s), 0 warning(s)
```

## What the gates read

**Samples.** Every `python` or `py` fenced block. `python.samples` picks how: `compile` (default, syntax only),
`mypy` (types) or `run` (executes each block, for doctest-style READMEs). Skip a block with `<!-- skip -->`, and
keep samples short with hidden setup:

````markdown
<!-- setup python
from acme.billing import Client
client = Client()
-->

```python
client.charge(100)
```
````

**Public API.** Modules under `python.roots` (default `src`, else the root) whose names have no leading `_`.
`__all__` decides what a module exports when it defines it; otherwise every public top-level function, class and
constant, with public methods and properties. Re-exports in `__init__.py` count under the package's name.

**Docstrings.** Google (`Args:`), NumPy (`Parameters`) and Sphinx (`:param x:`) parameters are understood. A
class's `__init__` parameters may be documented on the class.

## Example

A docstring the gates accept:

```python
def charge(amount: int, currency: str = "EUR") -> str:
    """Charge a card.

    Args:
        amount: The amount in cents.
        currency: An ISO 4217 code.

    Returns:
        The payment id.
    """
    return f"{amount}{currency}"
```

## Docs

- [Rules](../../docs/rules/), one page each
- [Configuration](../../docs/configuration.md): `docs-gates.json`, or `[tool.docs-gates]` in `pyproject.toml`
- [Design](../../docs/architecture/design.md)

MIT licensed. See [LICENSE](LICENSE) and [NOTICE](NOTICE).
