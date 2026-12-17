import { existsSync, readFileSync } from "node:fs";
import { type PullRequestComment, reportActionOf } from "../src/pullRequestReport.ts";

const [group, reportsDirectory] = process.argv.slice(2);
const { GITHUB_TOKEN: token, GITHUB_REPOSITORY: repository, PULL_REQUEST: pullRequest, RUN_URL: runUrl } = process.env;

if (!token || !repository || !pullRequest || !runUrl) {
  console.log("not a pull request run: nothing to report");
} else {
  const read = (file: string) => (existsSync(`${reportsDirectory}/${file}`) ? readFileSync(`${reportsDirectory}/${file}`, "utf8") : "");
  const outcome = { group, passed: read("verdict").trim() === "passed", summary: read("summary.md") || "No report: the group stopped before writing one.", runUrl };
  const api = (path: string, init: RequestInit = {}) =>
    fetch(`https://api.github.com/repos/${repository}${path}`, {
      ...init,
      headers: { Authorization: `Bearer ${token}`, Accept: "application/vnd.github+json", "User-Agent": "pricing-platform-ci", ...(init.headers ?? {}) },
    });
  const comments: PullRequestComment[] = [];
  for (let page = 1; page <= 10; page += 1) {
    const response = await api(`/issues/${pullRequest}/comments?per_page=100&page=${page}`);
    const batch = (await response.json()) as PullRequestComment[];
    comments.push(...batch.map(({ id, body }) => ({ id, body })));
    if (batch.length < 100) {
      break;
    }
  }
  const action = reportActionOf(outcome, comments);
  if (action.kind === "create") {
    await api(`/issues/${pullRequest}/comments`, { method: "POST", body: JSON.stringify({ body: action.body }) });
  } else if (action.kind === "update") {
    await api(`/issues/comments/${action.id}`, { method: "PATCH", body: JSON.stringify({ body: action.body }) });
  }
  console.log(`pull request #${pullRequest}, check (${group}): ${action.kind}`);
}
