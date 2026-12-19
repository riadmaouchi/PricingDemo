import { contractingMigrationsBetween } from "../src/contractingMigrations.ts";

const verdict = contractingMigrationsBetween("/baseline", "/workspace");
console.log(verdict.report);
process.exitCode = verdict.passed ? 0 : 1;
