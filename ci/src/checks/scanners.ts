import { type Container, ReturnType } from "@dagger.io/dagger";
import { lastLines } from "../testReports.js";
import { keptReports } from "./keptReports.js";

export async function scannedWithFindings(name: string, scanner: Container, scan: string[], sarifPath: string): Promise<string> {
  const scanned = scanner.withExec(scan, { expect: ReturnType.Any });
  const exitCode = await scanned.exitCode();
  keptReports.sarif.push({ name, file: scanned.file(sarifPath) });
  const output = await scanned.stdout();
  if (exitCode !== 0) {
    throw new Error(`${name} found what it must refuse (exit code ${exitCode}):\n${lastLines(output + (await scanned.stderr()), 80)}`);
  }
  return output;
}
