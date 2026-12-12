## What and why

<!-- What does this PR change, and why? Link the issue if there is one. -->

## Checklist

- [ ] `npm run check` passes locally
- [ ] Changeset added (`npm run changeset`, or `npx changeset add --empty` if nothing ships)
- [ ] Python or .NET change: entry under `## Unreleased` in that package's `CHANGELOG.md`
- [ ] Or nothing users would notice ships: `no-changelog` label (CI requires one of these when a package's published files change)
- [ ] Changed gate behavior: a case in `conformance/`, passing in all three packages
- [ ] New or changed rule: unit tests, `docs/rules/` page, README gates table
- [ ] Install steps, config keys or rule codes changed: setup skills in `plugins/` updated and versions bumped
- [ ] Defaults stay overridable through `docs-gates.json`
