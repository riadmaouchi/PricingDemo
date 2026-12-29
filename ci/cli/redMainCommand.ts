import { commitThatFailed, mainRunsOf, type OpenIssue, openIssueTitled, repairs, requestsFollowing } from "../src/watchReport.ts";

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
const openIssues = (await listed.json()) as OpenIssue[];
const openIssue = openIssueTitled(openIssues, runs.title);
const failed = commitThatFailed(openIssues.find((issue) => issue.number === openIssue)?.body);
if (result === "passed" && failed !== undefined) {
  const compared = await fetch(`${api}/compare/${failed}...${commit}`, { headers });
  if (!compared.ok) {
    throw new Error(`Comparing ${commit} with ${failed} answered ${compared.status}.`);
  }
  const { status } = (await compared.json()) as { status: string };
  if (!repairs(status)) {
    console.log(`${commit} is ${status} of ${failed}, the commit that failed: the issue stays open`);
    process.exit(0);
  }
}
const requests = requestsFollowing(runs, result === "passed", openIssue);
for (const request of requests) {
  const answered = await fetch(`${api}/${request.path}`, { method: request.method, headers, body: JSON.stringify(request.body) });
  if (!answered.ok) {
    throw new Error(`${request.method} ${request.path} answered ${answered.status}.`);
  }
  console.log(`${request.method} ${request.path}`);
}
