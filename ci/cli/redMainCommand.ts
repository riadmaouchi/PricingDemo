import { mainRunsOf, type OpenIssue, openIssueTitled, requestsFollowing } from "../src/watchReport.ts";

const [result = "", runUrl = "", commit = ""] = process.argv.slice(2);
const runs = mainRunsOf(process.env.SCHEDULE ?? "", runUrl, commit);
const repository = process.env.GITHUB_REPOSITORY;
const headers = {
  Authorization: `Bearer ${process.env.GITHUB_TOKEN}`,
  Accept: "application/vnd.github+json",
  "User-Agent": "pricing-platform-ci",
};
const api = `https://api.github.com/repos/${repository}`;
const listed = await fetch(`${api}/issues?state=open&per_page=100`, { headers });
if (!listed.ok) {
  throw new Error(`Listing the open issues answered ${listed.status}.`);
}
const requests = requestsFollowing(runs, result === "passed", openIssueTitled((await listed.json()) as OpenIssue[], runs.title));
for (const request of requests) {
  const answered = await fetch(`${api}/${request.path}`, { method: request.method, headers, body: JSON.stringify(request.body) });
  if (!answered.ok) {
    throw new Error(`${request.method} ${request.path} answered ${answered.status}.`);
  }
  console.log(`${request.method} ${request.path}`);
}
