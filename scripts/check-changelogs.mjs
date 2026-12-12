// Changelog gate. Run with `npm run check:changelogs`; `npm run check` and CI run it too.
//
// Every package keeps a CHANGELOG.md in the same shape (see CONTRIBUTING.md#changelogs):
//
//   # <package name>
//
//   ## Unreleased          (hand-written changelogs only: Python and C#)
//
//   ## 0.2.0
//
//   ### Minor Changes
//
//   - ...
//
// Changesets writes the npm one. This script fails when a changelog is missing, its title is not the package
// name, a heading is out of shape or out of order, or the newest version heading is not the package's version.
import { readFileSync } from "node:fs";
import path from "node:path";

const root = path.resolve(import.meta.dirname, "..");
const read = (file) => readFileSync(path.join(root, file), "utf8");

/** Each package: its name, where its version lives, and whether its changelog is written by hand. */
const PACKAGES = [
  {
    name: "docs-drift-gates (npm)",
    title: "docs-drift-gates",
    dir: "packages/node",
    version: () => JSON.parse(read("packages/node/package.json")).version,
    handWritten: false,
  },
  {
    name: "docs-drift-gates (PyPI)",
    title: "docs-drift-gates",
    dir: "packages/python",
    version: () => read("packages/python/pyproject.toml").match(/^version = "([^"]+)"$/m)?.[1],
    handWritten: true,
  },
  {
    name: "DocsDriftGates",
    title: "DocsDriftGates",
    dir: "packages/dotnet",
    version: () =>
      read("packages/dotnet/src/DocsDriftGates/DocsDriftGates.csproj").match(
        /<Version>([^<]+)<\/Version>/,
      )?.[1],
    handWritten: true,
  },
];

const SEMVER = /^(\d+)\.(\d+)\.(\d+)$/;
const SECTIONS = new Set(["Major Changes", "Minor Changes", "Patch Changes"]);

/** Negative when a < b. Both are plain x.y.z versions. */
const compare = (a, b) => {
  const [pa, pb] = [a, b].map((v) => v.match(SEMVER).slice(1).map(Number));
  return pa[0] - pb[0] || pa[1] - pb[1] || pa[2] - pb[2];
};

const problems = [];

for (const pkg of PACKAGES) {
  const file = `${pkg.dir}/CHANGELOG.md`;
  const report = (message) => problems.push(`${file}: ${message}`);

  let text;
  try {
    text = read(file);
  } catch {
    report("missing");
    continue;
  }

  const version = pkg.version();
  if (!version || !SEMVER.test(version)) {
    report(`cannot read a plain x.y.z version for ${pkg.name} (found ${JSON.stringify(version)})`);
    continue;
  }

  const lines = text.split("\n");
  if (lines[0] !== `# ${pkg.title}`) report(`the first line must be "# ${pkg.title}"`);

  const versions = [];
  lines.forEach((line, index) => {
    const where = `line ${index + 1}`;
    if (line.startsWith("## ")) {
      const heading = line.slice(3);
      if (heading === "Unreleased") {
        if (!pkg.handWritten)
          report(`${where}: "## Unreleased" is for hand-written changelogs; use a changeset`);
        else if (versions.length > 0)
          report(`${where}: "## Unreleased" must come before every version`);
      } else if (SEMVER.test(heading)) {
        versions.push(heading);
      } else {
        report(`${where}: "## ${heading}" is not "## Unreleased" or "## x.y.z"`);
      }
    } else if (line.startsWith("### ") && !SECTIONS.has(line.slice(4))) {
      report(
        `${where}: "${line}" must be one of ${[...SECTIONS].map((s) => `"### ${s}"`).join(", ")}`,
      );
    }
  });

  if (versions.length === 0) {
    report(`no "## x.y.z" heading; add one for ${version}`);
    continue;
  }
  if (versions[0] !== version) {
    report(`the newest heading is ${versions[0]} but ${pkg.name} is at ${version}`);
  }
  for (let i = 1; i < versions.length; i++) {
    if (compare(versions[i - 1], versions[i]) <= 0) {
      report(
        `"## ${versions[i - 1]}" must come before "## ${versions[i]}" (newest first, no duplicates)`,
      );
    }
  }
}

if (problems.length > 0) {
  console.error(`Changelog check failed:\n${problems.map((p) => `  - ${p}`).join("\n")}`);
  process.exit(1);
}
console.log(`Changelogs OK: ${PACKAGES.map((p) => `${p.name}@${p.version()}`).join(", ")}`);
