import type { Surface } from "./surface/model.js";

/** One entry of an API snapshot file: what a reviewer needs to see a public API change. */
export interface SnapshotEntry {
  /** Dotted id. */
  id: string;
  /** Declaration kind. */
  kind: string;
  /** Normalized signature. */
  signature: string;
  /** Whether it has a doc comment. */
  documented: boolean;
}

/**
 * The snapshot of a surface: one entry per declaration, sorted, without file positions so moving code is not
 * a change. The Python and C# packages write the same format.
 */
export function toSnapshot(surface: Surface): SnapshotEntry[] {
  return surface.declarations.map((d) => ({
    id: d.id,
    kind: d.kind,
    signature: d.signature,
    documented: d.doc !== undefined,
  }));
}

/** Serializes a snapshot as the file content: two-space JSON with a final newline. */
export const serializeSnapshot = (entries: SnapshotEntry[]): string =>
  `${JSON.stringify(entries, null, 2)}\n`;

/** The lines that differ between two snapshots, as `- old` and `+ new` lines; empty when they agree. */
export function diffSnapshots(expected: SnapshotEntry[], actual: SnapshotEntry[]): string[] {
  const key = (e: SnapshotEntry): string =>
    `${e.kind} ${e.id}: ${e.signature}${e.documented ? "" : " (undocumented)"}`;
  const before = new Set(expected.map(key));
  const after = new Set(actual.map(key));
  return [
    ...[...before].filter((line) => !after.has(line)).map((line) => `- ${line}`),
    ...[...after].filter((line) => !before.has(line)).map((line) => `+ ${line}`),
  ];
}
