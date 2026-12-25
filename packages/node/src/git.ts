import { execFileSync, spawnSync } from "node:child_process";
import { mkdtempSync, rmSync, statSync } from "node:fs";
import { tmpdir } from "node:os";
import path from "node:path";

const git = (root: string, args: string[]): string =>
  execFileSync("git", args, {
    cwd: root,
    encoding: "utf8",
    maxBuffer: 256 * 1024 * 1024,
    stdio: ["ignore", "pipe", "pipe"],
  });

/** The base side of a comparison: the merge base of a ref and HEAD, and what changed since. */
export interface BaseInfo {
  /** The merge base commit. */
  commit: string;
  /** Files changed between the merge base and the working tree, relative to the root. */
  changed: Set<string>;
  /** The root's path inside the repository (`""` at the top), to turn root paths into repo paths. */
  prefix: string;
  /** The repository's top folder. */
  top: string;
}

/**
 * Resolves `ref` to its merge base with HEAD and lists the files changed since, working tree included, so
 * uncommitted edits count locally the same way commits do in CI.
 *
 * @param root - The folder the gates run in; it can be a sub-folder of the repository.
 * @param ref - A branch, tag or commit, such as `origin/main`.
 */
export function resolveBase(root: string, ref: string): BaseInfo {
  let commit: string;
  try {
    commit = git(root, ["merge-base", ref, "HEAD"]).trim();
  } catch {
    throw new Error(
      `cannot find a merge base of "${ref}" and HEAD (fetch it, or check out with full history)`,
    );
  }
  const prefix = git(root, ["rev-parse", "--show-prefix"]).trim();
  const top = git(root, ["rev-parse", "--show-toplevel"]).trim();
  const changed = new Set<string>();
  const add = (out: string): void => {
    for (const file of out.split("\n").filter(Boolean)) {
      if (file.startsWith(prefix)) changed.add(file.slice(prefix.length));
    }
  };
  add(git(root, ["diff", "--name-only", "--no-renames", commit]));
  add(git(root, ["ls-files", "--others", "--exclude-standard", "--full-name"]));
  return { commit, changed, prefix, top };
}

/** The content of `file` (relative to the root) at `base`, or undefined when it did not exist. */
export function showAtBase(root: string, base: BaseInfo, file: string): string | undefined {
  try {
    return git(root, ["show", `${base.commit}:${base.prefix}${file}`]);
  } catch {
    return undefined;
  }
}

/**
 * Writes the root's tree at `base` to a temporary folder and calls `use` with it, then deletes the folder.
 *
 * @param root - The folder the gates run in.
 * @param base - The base to extract.
 * @param use - Called with the folder that holds the root as it was at the base.
 */
export function withBaseTree<T>(root: string, base: BaseInfo, use: (dir: string) => T): T {
  const dir = mkdtempSync(path.join(tmpdir(), "docs-gates-base-"));
  try {
    const archive = spawnSync("git", ["archive", "--format=tar", base.commit, base.prefix || "."], {
      cwd: base.top,
      maxBuffer: 1024 * 1024 * 1024,
    });
    if (archive.status !== 0) throw new Error(`git archive failed: ${archive.stderr.toString()}`);
    const tar = spawnSync("tar", ["-xf", "-", "-C", dir], { input: archive.stdout });
    if (tar.status !== 0) throw new Error(`tar failed: ${tar.stderr.toString()}`);
    return use(base.prefix ? path.join(dir, base.prefix) : dir);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
}

/**
 * The files git sees under `root`: tracked ones and untracked ones it does not ignore, that exist as files in the
 * working tree (relative to the root, `/`-separated, sorted). Undefined when the root is not in a git repository.
 *
 * @param root - The folder the gates run in.
 */
export function listGitFiles(root: string): string[] | undefined {
  let out: string;
  try {
    out = git(root, ["ls-files", "-z", "--cached", "--others", "--exclude-standard"]);
  } catch {
    return undefined;
  }
  const files = new Set(out.split("\0").filter(Boolean));
  return [...files]
    .filter((file) => statSync(path.join(root, file), { throwIfNoEntry: false })?.isFile() === true)
    .sort();
}
