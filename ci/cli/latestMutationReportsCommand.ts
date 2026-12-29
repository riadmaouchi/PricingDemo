import { execFileSync } from "node:child_process";
import { cpSync, mkdtempSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { mutationArtifactsOldestFirst, type ReportArtifact } from "../src/latestMutationReports.ts";

const [reportsDirectory = "test-reports", repository = "riadmaouchi/PricingDemo"] = process.argv.slice(2);
const nightsReadBack = 14;

const linesOf = (path: string, query: string) =>
  execFileSync("gh", ["api", path, "--jq", query], { encoding: "utf8" }).split("\n").filter((line) => line !== "");

const nightlyRuns = linesOf(`repos/${repository}/actions/workflows/ci.yml/runs?branch=main&event=schedule&per_page=${nightsReadBack}`, ".workflow_runs[].id");
const artifacts = nightlyRuns.flatMap((runId) =>
  linesOf(`repos/${repository}/actions/runs/${runId}/artifacts?per_page=100`, ".artifacts[] | select(.expired | not) | {name, createdAt: .created_at}").map(
    (line): ReportArtifact => ({ ...JSON.parse(line), runId: Number(runId) }),
  ),
);

for (const { name, runId, createdAt } of mutationArtifactsOldestFirst(artifacts)) {
  const directory = mkdtempSync(join(tmpdir(), "mutation-report-"));
  execFileSync("gh", ["run", "download", String(runId), "--repo", repository, "--name", name, "--dir", directory]);
  cpSync(directory, reportsDirectory, { recursive: true });
  rmSync(directory, { recursive: true, force: true });
  console.log(`${name} of run ${runId}, ${createdAt}`);
}
