// Plugin marketplace gate. Run with `npm run check:marketplace`; `npm run check` and CI run it too.
//
// `.claude-plugin/marketplace.json` lists the AI assistant plugins in `plugins/` (Claude Code and GitHub Copilot
// CLI both read it). This script fails when an entry points at a missing folder, a plugin's own
// `.claude-plugin/plugin.json` disagrees with its entry (name, version, description), a plugin has no skill, or a
// skill's SKILL.md has no frontmatter `name` matching its folder and a `description`.
// `claude plugin validate .` checks the schema itself; this covers what keeps the files consistent.
import { existsSync, readdirSync, readFileSync } from "node:fs";
import path from "node:path";

const root = path.resolve(import.meta.dirname, "..");
const readJson = (file) => JSON.parse(readFileSync(path.join(root, file), "utf8"));
const KEBAB = /^[a-z0-9]+(-[a-z0-9]+)*$/;

const problems = [];
const marketplace = readJson(".claude-plugin/marketplace.json");

if (!KEBAB.test(marketplace.name ?? "")) problems.push("marketplace: name must be kebab-case");
if (!marketplace.owner?.name) problems.push("marketplace: owner.name is required");
if (!Array.isArray(marketplace.plugins) || marketplace.plugins.length === 0) {
  problems.push("marketplace: plugins must be a non-empty array");
}

const listed = new Set();
for (const entry of marketplace.plugins ?? []) {
  const where = `marketplace: plugin "${entry.name}"`;
  if (!KEBAB.test(entry.name ?? "")) problems.push(`${where}: name must be kebab-case`);
  if (listed.has(entry.name)) problems.push(`${where}: listed twice`);
  listed.add(entry.name);
  if (typeof entry.source !== "string" || !entry.source.startsWith("./plugins/")) {
    problems.push(`${where}: source must be a "./plugins/<name>" path`);
    continue;
  }
  const dir = entry.source.slice(2);
  const manifestPath = path.join(dir, ".claude-plugin", "plugin.json");
  if (!existsSync(path.join(root, manifestPath))) {
    problems.push(`${where}: ${manifestPath} does not exist`);
    continue;
  }
  const manifest = readJson(manifestPath);
  for (const field of ["name", "version", "description"]) {
    if (manifest[field] !== entry[field]) {
      problems.push(`${manifestPath}: ${field} differs from its marketplace entry`);
    }
  }

  const skillsDir = path.join(root, dir, "skills");
  const skills = existsSync(skillsDir)
    ? readdirSync(skillsDir, { withFileTypes: true }).filter((d) => d.isDirectory())
    : [];
  if (skills.length === 0) problems.push(`${dir}: has no skills/<name>/SKILL.md`);
  for (const skill of skills) {
    const file = path.join(dir, "skills", skill.name, "SKILL.md");
    if (!existsSync(path.join(root, file))) {
      problems.push(`${file}: missing`);
      continue;
    }
    const frontmatter = readFileSync(path.join(root, file), "utf8").match(
      /^---\n([\s\S]*?)\n---\n/,
    )?.[1];
    const field = (key) => frontmatter?.match(new RegExp(`^${key}:\\s*(.+)$`, "m"))?.[1].trim();
    if (!frontmatter) problems.push(`${file}: no YAML frontmatter`);
    else {
      if (field("name") !== skill.name)
        problems.push(`${file}: frontmatter name must be "${skill.name}"`);
      if (!field("description")) problems.push(`${file}: frontmatter description is required`);
    }
  }
}

for (const dir of readdirSync(path.join(root, "plugins"))) {
  if (!listed.has(dir))
    problems.push(`plugins/${dir}: not listed in .claude-plugin/marketplace.json`);
}

if (problems.length > 0) {
  console.error(problems.map((p) => `✗ ${p}`).join("\n"));
  process.exit(1);
}
console.log(`✓ marketplace: ${listed.size} plugins consistent`);
