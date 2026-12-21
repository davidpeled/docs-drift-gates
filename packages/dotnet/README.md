# DocsDriftGates

CI gates that keep C# docs honest, as a .NET tool (`docs-gates`). They fail a build when:

- a C# code sample in a Markdown file no longer compiles (DOC001),
- a README command tagged `test` fails or prints something else (DOC002),
- a public type or member has no XML doc comment (DOC003), or its `<param>` tags do not match the signature
  (DOC004),
- a pull request changes a public signature but not its docs (DOC005), or the docs reference a symbol that no
  longer exists (DOC006),
- a version bump in a `.csproj` or `Directory.Build.props` comes without a changelog entry (DOC007), or the
  changelog has no heading for the current version (DOC008),
- a file has no owner in CODEOWNERS (DOC009), once you turn that rule on.

The same rules, config file and CLI are available for [TypeScript](../node/README.md) and
[Python](../python/README.md), so a polyglot repository gets one set of gates.

## Install

```bash
dotnet new tool-manifest   # once per repository
dotnet tool install DocsDriftGates
```

The tool targets .NET 8 and rolls forward to any newer runtime. It ships its own Roslyn, so it needs no build of
your project.

## Use

```bash
dotnet docs-gates check                     # samples, api, drift, changelog
dotnet docs-gates check --base origin/main  # also DOC005 and DOC007, which compare with a base
dotnet docs-gates commands --container mcr.microsoft.com/dotnet/sdk:10.0
```

On a GitHub pull request the base defaults to `origin/$GITHUB_BASE_REF`, and `--format github` turns findings
into annotations on the diff. See [CI recipes](../../docs/ci.md).

## What the gates read

**Samples.** Every `cs`, `csharp` or `c#` fenced block is compiled in memory against the running .NET's framework
assemblies, with the SDK's implicit usings. A block with top-level statements compiles as a program, any other as
a library. Add your own assemblies with `csharp.references` so samples can use your API:

<!-- skip -->

```json
{ "csharp": { "references": ["src/Acme.Billing/bin/Release/net8.0/Acme.Billing.dll"] } }
```

Skip a block with `<!-- skip -->`, and keep samples short with hidden setup (`<!-- setup csharp` ... `-->`).

**Public API.** `public` types in `csharp.sources` (default `src/**/*.cs`, without tests and generated code), and
their `public` and `protected` members. The surface is read from syntax alone, so it is fast and needs no restore.
`override` members inherit their base member's doc and `<inheritdoc/>` skips the `<param>` check. A record's
primary-constructor parameters are documented with `<param>` on the record.

## Example

An XML doc comment the gates accept:

```csharp
namespace Acme.Billing;

/// <summary>Charges cards.</summary>
public static class Payments
{
    /// <summary>Charges a card.</summary>
    /// <param name="amount">The amount in cents.</param>
    /// <param name="currency">An ISO 4217 code.</param>
    /// <returns>The payment id.</returns>
    public static string Charge(long amount, string currency = "EUR") => $"{amount}{currency}";
}
```

## Docs

- [Rules](../../docs/rules/), one page each
- [Configuration](../../docs/configuration.md): `docs-gates.json`
- [Design](../../docs/architecture/design.md)

MIT licensed. See [LICENSE](LICENSE) and [NOTICE](NOTICE).
