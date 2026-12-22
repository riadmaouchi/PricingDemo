import { execFileSync } from "node:child_process";
import { existsSync, readFileSync, writeFileSync } from "node:fs";
import { baselineCommitOf, baselineFollowingRenames, deskRenamesOf } from "../src/mutationBaseline.ts";

const [reportPath = ".desk-mutation-baseline/stryker-incremental.json", matchedCacheKey = ""] = process.argv.slice(2);
const baseline = baselineCommitOf(matchedCacheKey);
if (!existsSync(reportPath) || baseline === null) {
  console.log(`desk mutation baseline: nothing to follow (${existsSync(reportPath) ? `no commit in "${matchedCacheKey}"` : "no baseline"})`);
} else {
  const nameStatus = execFileSync("git", ["diff", "--name-status", "--find-renames", baseline, "HEAD", "--", "web/"], { encoding: "utf8" });
  const renames = deskRenamesOf(nameStatus);
  writeFileSync(reportPath, JSON.stringify(baselineFollowingRenames(JSON.parse(readFileSync(reportPath, "utf8")), renames)));
  console.log(`desk mutation baseline of ${baseline.slice(0, 8)}: ${renames.size} renamed desk files followed`);
}
