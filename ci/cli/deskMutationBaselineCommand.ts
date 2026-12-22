import { existsSync, readFileSync, writeFileSync } from "node:fs";
import { baselineCommitOf, baselineFollowingRenames, deskRenamesOf } from "../src/mutationBaseline.ts";

const [action = "", argument = ""] = process.argv.slice(2);
if (action === "commit") {
  console.log(baselineCommitOf(argument) ?? "");
} else if (action === "follow" && existsSync(argument)) {
  const renames = deskRenamesOf(readFileSync(0, "utf8"));
  writeFileSync(argument, JSON.stringify(baselineFollowingRenames(JSON.parse(readFileSync(argument, "utf8")), renames)));
  console.log(`desk mutation baseline: ${renames.size} renamed desk files followed`);
} else {
  console.log(`desk mutation baseline: nothing to follow (${action} ${argument})`);
}
