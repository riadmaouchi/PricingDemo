import { filesWithCarriageReturns, lineEndingsVerdict } from "../src/lineEndings.ts";

const verdict = lineEndingsVerdict(filesWithCarriageReturns("/workspace"));
console.log(verdict.report);
process.exitCode = verdict.passed ? 0 : 1;
