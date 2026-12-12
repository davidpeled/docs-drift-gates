// License gate. Run with `npm run check:licenses`; the Security workflow runs it too.
//
//   1. Runtime dependencies: everything a user installs with the published packages (non-dev entries of
//      package-lock.json). Each must be permissive (MIT, ISC, BSD, Apache-2.0, ...).
//   2. Everything installed (dev tooling, never shipped): no strong copyleft, no unlicensed or unknown packages.
//
// Anything that is not on the allow-lists fails the check, so a new dependency with a surprising license is
// a decision someone has to make, not something that slips in.
import { readFileSync } from "node:fs";
import path from "node:path";

const root = path.resolve(import.meta.dirname, "..");

/** Fine for what users install with the plugin. */
const SHIPPABLE = new Set([
  "MIT",
  "ISC",
  "BSD-2-Clause",
  "BSD-3-Clause",
  "Apache-2.0",
  "0BSD",
  "BlueOak-1.0.0",
]);
/** Fine for build and test tooling that is never shipped: also file-level copyleft and other permissive terms. */
const TOOLING = new Set([
  ...SHIPPABLE,
  "MPL-2.0",
  "Python-2.0",
  "CC0-1.0",
  "Unlicense",
  "CC-BY-4.0",
]);

/** Whether an SPDX expression like "(MIT OR Apache-2.0)" or "MIT AND ISC" is acceptable under `allowed`. */
function acceptable(expression, allowed) {
  const ors = expression.replace(/[()]/g, "").split(/\s+OR\s+/i);
  return ors.some((option) => option.split(/\s+AND\s+/i).every((id) => allowed.has(id.trim())));
}

function licenseOf(entry, location) {
  if (typeof entry.license === "string") return entry.license;
  // The lockfile omits the field for some packages; fall back to the installed package.json.
  try {
    const pkg = JSON.parse(readFileSync(path.join(root, location, "package.json"), "utf8"));
    if (typeof pkg.license === "string") return pkg.license;
    if (pkg.license?.type) return pkg.license.type;
    if (Array.isArray(pkg.licenses)) return pkg.licenses.map((l) => l.type ?? l).join(" OR ");
  } catch {
    // Optional package not installed on this platform.
  }
  return "UNKNOWN";
}

const lock = JSON.parse(readFileSync(path.join(root, "package-lock.json"), "utf8"));
const packages = Object.entries(lock.packages)
  .filter(([location, entry]) => location.includes("node_modules/") && !entry.link)
  .map(([location, entry]) => ({
    name: entry.name ?? location.split("node_modules/").pop(),
    version: entry.version,
    license: licenseOf(entry, location),
    runtime: !entry.dev && !entry.devOptional,
    optional: Boolean(entry.optional),
  }));

const problems = [];
for (const pkg of packages) {
  const allowed = pkg.runtime ? SHIPPABLE : TOOLING;
  if (pkg.license === "UNKNOWN" && pkg.optional) continue; // platform-specific binary that is not installed here
  if (!acceptable(pkg.license, allowed)) {
    problems.push(
      `✗ ${pkg.name}@${pkg.version} is ${pkg.license}, which is not on the ${pkg.runtime ? "runtime" : "tooling"} allow-list.`,
    );
  }
}

const runtime = packages.filter((pkg) => pkg.runtime);
const counts = {};
for (const pkg of packages) counts[pkg.license] = (counts[pkg.license] ?? 0) + 1;
console.log(
  `${runtime.length} runtime packages (installed by users): ${[...new Set(runtime.map((p) => p.license))].join(", ")}`,
);
console.log(
  `${packages.length} packages in total: ${Object.entries(counts)
    .sort((a, b) => b[1] - a[1])
    .map(([license, n]) => `${license} ${n}`)
    .join(", ")}`,
);

if (problems.length > 0) {
  problems.forEach((problem) => console.error(problem));
  process.exit(1);
}
console.log("✓ licenses OK");
