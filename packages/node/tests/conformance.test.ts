import { describe, expect, it } from "vitest";
import { runGates, type GateName } from "../src/index.ts";
import { expected, loadCases, withCase } from "./conformance.ts";

describe("conformance cases", () => {
  for (const testCase of loadCases("typescript")) {
    it(`${testCase.name}: ${testCase.description}`, () => {
      const found = withCase(testCase, (root, base) =>
        runGates({ root, ...(base ? { base } : {}), gates: testCase.gates as GateName[] }),
      );
      const summary = found.findings.map((f) => `${f.file}:${f.line} ${f.code}`).sort();
      expect(
        summary,
        found.findings.map((f) => `${f.file}:${f.line} ${f.code} ${f.message}`).join("\n"),
      ).toEqual(expected(testCase, "typescript"));
    });
  }
});
