import { existsSync, mkdirSync, readdirSync, readFileSync, statSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { type DeskMutationReport, filesMatching, mergedDeskMutation, sharedBetweenRunners, wholeDeskMutationParts } from "../src/deskMutationParts.ts";
import { mutationScoreOf, mutationTallyOf } from "../src/projectBadges.ts";
import { groupSummary } from "../src/testReports.ts";

const [action = "", ...options] = process.argv.slice(2);
const web = join(import.meta.dirname, "..", "..", "web");
const { mutate, thresholds } = JSON.parse(readFileSync(join(web, "stryker.config.json"), "utf8")) as { mutate: string[]; thresholds: { break: number } };
const deskFiles = ["packages", "apps"].flatMap((folder) =>
  readdirSync(join(web, folder), { recursive: true, encoding: "utf8" })
    .map((path) => `${folder}/${path}`)
    .filter((path) => path.endsWith(".ts") && !path.includes("node_modules"))
    .map((path) => ({ path, size: statSync(join(web, path)).size })),
);
const parts = sharedBetweenRunners(filesMatching(deskFiles, mutate), wholeDeskMutationParts);

if (action === "files") {
  console.log((parts[Number(options[0]) - 1] ?? []).join(","));
} else if (action === "merge") {
  const [partsDirectory = "", reportDirectory = ""] = options;
  const reports = new Map<number, DeskMutationReport>();
  for (let part = 1; part <= wholeDeskMutationParts; part++) {
    const report = join(partsDirectory, `desk-mutation-part-${part}`, "stryker-incremental.json");
    if (existsSync(report)) {
      reports.set(part, JSON.parse(readFileSync(report, "utf8")));
    }
  }
  const merged = mergedDeskMutation(reports, parts);
  const score = mutationScoreOf([mutationTallyOf("Desk", merged)]) ?? 0;
  const passed = score >= thresholds.break && reports.size === wholeDeskMutationParts;
  const outcome = `mutation score ${score} (at least ${thresholds.break}), ${reports.size} of ${wholeDeskMutationParts} parts reported`;
  const outcomeWhenPassed = passed ? `${outcome}\n` : "";
  const summary = `${groupSummary("desk-mutation", passed, outcome, [])}${outcomeWhenPassed}`;
  mkdirSync(reportDirectory, { recursive: true });
  writeFileSync(join(reportDirectory, "stryker-incremental.json"), JSON.stringify(merged));
  writeFileSync(join(reportDirectory, "summary.md"), summary);
  writeFileSync(join(reportDirectory, "verdict"), passed ? "passed" : "failed");
  console.log(summary);
} else {
  throw new Error(`unknown action: ${action}`);
}
