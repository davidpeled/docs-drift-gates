import { readFileSync } from "node:fs";
import path from "node:path";
import type { GatesConfig } from "../config.js";
import type { BaseInfo } from "../git.js";
import { findFiles } from "../glob.js";
import { parseMarkdown, type MarkdownDoc } from "../markdown.js";

/** What every gate gets: the root, the config, the base (when given) and the Markdown files. */
export interface GateContext {
  /** Absolute path of the folder the gates run in. */
  root: string;
  /** The resolved config. */
  config: GatesConfig;
  /** The base to compare with, when `--base` was given. */
  base?: BaseInfo;
  /** Markdown files the gates read, relative to the root. */
  docs: string[];
  /** Parses a Markdown file (relative to the root), cached. */
  markdown(file: string): MarkdownDoc;
  /** Reads a file relative to the root. */
  read(file: string): string;
}

/** Builds the context of a run. */
export function createContext(root: string, config: GatesConfig, base?: BaseInfo): GateContext {
  const cache = new Map<string, MarkdownDoc>();
  const read = (file: string): string => readFileSync(path.join(root, file), "utf8");
  return {
    root,
    config,
    ...(base ? { base } : {}),
    docs: findFiles(root, config.docs, config.exclude),
    read,
    markdown(file) {
      let doc = cache.get(file);
      if (!doc) {
        doc = parseMarkdown(read(file));
        cache.set(file, doc);
      }
      return doc;
    },
  };
}
