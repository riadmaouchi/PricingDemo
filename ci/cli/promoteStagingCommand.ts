import { appendFileSync, readFileSync, writeFileSync } from "node:fs";
import { promotedEnvironment, promotionBranchOf, promotionTitleOf } from "../src/stagingPromotion.ts";

const [version = ""] = process.argv.slice(2);
const stagingEnvironment = "deploy/environments/staging.yaml";
writeFileSync(stagingEnvironment, promotedEnvironment(readFileSync(stagingEnvironment, "utf8"), version));
const outputs = process.env.GITHUB_OUTPUT;
if (outputs) {
  appendFileSync(outputs, `branch=${promotionBranchOf(version)}\ntitle=${promotionTitleOf(version)}\n`);
}
console.log(`${stagingEnvironment} runs ${version}`);
