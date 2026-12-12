// Changelog entry gate for pull requests. Run by the `Workspace` job in .github/workflows/ci.yml.
//
//   node scripts/check-changelog-entries.mjs <base>
//
// A PR that changes what a package publishes must say so in that package's changelog. "What a package
// publishes" is the `published` named input in its project.json (sources, manifest, README, LICENSE, NOTICE),
// so tests, docs, examples, benchmarks and lock files never need an entry. For each package whose published
// files changed between the merge base of <base> and HEAD:
//
//   - npm (packages/node): the PR adds or edits a changeset that names the package (`npm run changeset`).
//     An empty changeset does not count.
//   - Python and C#: the PR adds a bullet (a `- ` line) to the package's CHANGELOG.md, under `## Unreleased`
//     or under the new version heading of a release PR.
//
// Opt out with the `no-changelog` label on the PR (a change that ships but needs no note, such as a README
// typo); the workflow skips this script then.
import { execFileSync } from "node:child_process";
import { readFileSync } from "node:fs";
import path from "node:path";

const root = path.resolve(import.meta.dirname, "..");

/** The packages, as Nx projects, and how each records a change. */
const PACKAGES = [
  { project: "node-gates", name: "docs-drift-gates", kind: "changeset" },
  { project: "python-gates", name: "docs-drift-gates (PyPI)", kind: "changelog" },
  { project: "dotnet-gates", name: "DocsDriftGates", kind: "changelog" },
];

const run = (command, args) =>
  execFileSync(command, args, { cwd: root, encoding: "utf8", maxBuffer: 64 * 1024 * 1024 });

const base = process.argv[2];
if (!base) {
  console.error("Usage: node scripts/check-changelog-entries.mjs <base>");
  process.exit(2);
}
const mergeBase = run("git", ["merge-base", base, "HEAD"]).trim();
const changed = run("git", ["diff", "--name-only", "--no-renames", mergeBase, "HEAD"])
  .split("\n")
  .filter(Boolean);
const changedSet = new Set(changed);

/** Whether `file` (repo-relative) matches a `published` entry: a file or a `dir/**` glob. */
function matches(pattern, file) {
  if (pattern.endsWith("/**/*") || pattern.endsWith("/**")) {
    return file.startsWith(pattern.replace(/\/\*\*(\/\*)?$/, "/"));
  }
  return file === pattern;
}

/** A project's root and the repo-relative patterns of its `published` named input. */
function readProject(project) {
  const config = JSON.parse(run("npx", ["nx", "show", "project", project, "--json"]));
  const inputs = config.namedInputs?.published;
  if (!Array.isArray(inputs) || inputs.length === 0) {
    throw new Error(`${project} has no "published" named input in its project.json.`);
  }
  const patterns = inputs
    .filter((input) => typeof input === "string")
    .map((input) =>
      input
        .replace("{projectRoot}", config.root)
        .replace("{workspaceRoot}/", "")
        .replace(/^\.\//, ""),
    );
  return { root: config.root, patterns };
}

/** Package names listed in the frontmatter of the changesets this PR adds or edits. */
function changesetPackages() {
  const names = new Set();
  for (const file of changed) {
    if (!/^\.changeset\/[^/]+\.md$/.test(file) || file === ".changeset/README.md") continue;
    let text;
    try {
      text = readFileSync(path.join(root, file), "utf8");
    } catch {
      continue; // deleted in this PR
    }
    const frontmatter = /^---\r?\n([\s\S]*?)\r?\n---/.exec(text)?.[1] ?? "";
    for (const match of frontmatter.matchAll(/^\s*["']?([^"':\s]+)["']?\s*:/gm))
      names.add(match[1]);
  }
  return names;
}

/** Whether the PR adds a bullet to `changelog`. */
function addsBullet(changelog) {
  if (!changedSet.has(changelog)) return false;
  const diff = run("git", ["diff", "--unified=0", mergeBase, "HEAD", "--", changelog]);
  return diff.split("\n").some((line) => /^\+\s*- \S/.test(line));
}

const problems = [];
let checked = 0;
for (const pkg of PACKAGES) {
  const { root: projectRoot, patterns } = readProject(pkg.project);
  const touched = changed.filter((file) => patterns.some((pattern) => matches(pattern, file)));
  if (touched.length === 0) {
    console.log(`- ${pkg.name}: published files unchanged, no entry needed`);
    continue;
  }
  checked++;
  const shown = touched.slice(0, 5).join(", ") + (touched.length > 5 ? ", ..." : "");
  if (pkg.kind === "changeset") {
    if (changesetPackages().has(pkg.name)) {
      console.log(`✓ ${pkg.name}: changed (${shown}) and a changeset names it`);
    } else {
      problems.push(
        `✗ ${pkg.name} changed (${shown}) but no changeset in this PR names it. Run \`npm run changeset\` and pick it.`,
      );
    }
  } else {
    const changelog = `${projectRoot}/CHANGELOG.md`;
    if (addsBullet(changelog)) {
      console.log(`✓ ${pkg.name}: changed (${shown}) and ${changelog} gains an entry`);
    } else {
      problems.push(
        `✗ ${pkg.name} changed (${shown}) but ${changelog} gains no entry. Add a bullet under \`## Unreleased\` (CONTRIBUTING.md#changelogs).`,
      );
    }
  }
}

if (problems.length > 0) {
  problems.forEach((problem) => console.error(problem));
  console.error(
    'If the change needs no release note (it ships but changes nothing for users), add the "no-changelog" label to the PR.',
  );
  process.exit(1);
}
console.log(checked === 0 ? "✓ no package changed" : "✓ changelog entries OK");
