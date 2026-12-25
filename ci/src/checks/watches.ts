import { type Secret } from "@dagger.io/dagger";
import { type OpenIssue, openWatchIssueOf, watchReportRequests } from "../watchReport.js";

export async function reportWatches(watchesPassed: boolean, runUrl: string, repository: string, token: Secret): Promise<string> {
  const headers = {
    Authorization: `Bearer ${await token.plaintext()}`,
    Accept: "application/vnd.github+json",
    "User-Agent": "pricing-platform-ci",
  };
  const api = `https://api.github.com/repos/${repository}`;
  const listed = await fetch(`${api}/issues?state=open&per_page=100`, { headers });
  if (!listed.ok) {
    throw new Error(`Listing the open issues of ${repository} answered ${listed.status}.`);
  }
  const requests = watchReportRequests(watchesPassed, openWatchIssueOf((await listed.json()) as OpenIssue[]), runUrl);
  for (const request of requests) {
    const answered = await fetch(`${api}/${request.path}`, { method: request.method, headers, body: JSON.stringify(request.body) });
    if (!answered.ok) {
      throw new Error(`${request.method} ${request.path} answered ${answered.status}.`);
    }
  }
  return requests.length === 0 ? "watches green, no issue open" : requests.map((request) => `${request.method} ${request.path}`).join("\n");
}
