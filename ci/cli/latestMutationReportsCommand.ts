import { mutationArtifactsOldestFirst, type ReportArtifact } from "../src/latestMutationReports.ts";

const { GITHUB_REPOSITORY: repository, GITHUB_TOKEN: token } = process.env;
const nightsReadBack = 14;
const headers = { Authorization: `Bearer ${token}`, Accept: "application/vnd.github+json", "User-Agent": "pricing-platform-ci" };

const read = async (path: string) => {
  const answered = await fetch(`https://api.github.com/repos/${repository}/actions/${path}`, { headers });
  if (!answered.ok) {
    throw new Error(`GitHub answered ${answered.status} for ${path}`);
  }
  return answered.json();
};

const nights: { workflow_runs: { id: number }[] } = await read(`workflows/ci.yml/runs?branch=main&event=schedule&per_page=${nightsReadBack}`);
const artifacts = await Promise.all(
  nights.workflow_runs.map(async ({ id }): Promise<ReportArtifact[]> => {
    const listed: { artifacts: { name: string; expired: boolean; created_at: string }[] } = await read(`runs/${id}/artifacts?per_page=100`);
    return listed.artifacts.filter(({ expired }) => !expired).map(({ name, created_at }) => ({ name, runId: id, createdAt: created_at }));
  }),
);

for (const { runId, name } of mutationArtifactsOldestFirst(artifacts.flat())) {
  console.log(`${runId} ${name}`);
}
