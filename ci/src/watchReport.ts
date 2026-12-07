export const watchIssueTitle = "Watches: an advisory or an image vulnerability needs attention";

export type GitHubRequest = { method: "POST" | "PATCH"; path: string; body: Record<string, string> };

export type OpenIssue = { number: number; title: string; pull_request?: unknown };

export function openWatchIssueOf(openIssues: OpenIssue[]): number | undefined {
  return openIssues.find((issue) => issue.title === watchIssueTitle && issue.pull_request === undefined)?.number;
}

export function watchReportRequests(watchesPassed: boolean, openIssue: number | undefined, runUrl: string): GitHubRequest[] {
  if (watchesPassed) {
    return openIssue === undefined
      ? []
      : [
          { method: "POST", path: `issues/${openIssue}/comments`, body: { body: `Watches are green again: ${runUrl}` } },
          { method: "PATCH", path: `issues/${openIssue}`, body: { state: "closed" } },
        ];
  }
  if (openIssue !== undefined) {
    return [{ method: "POST", path: `issues/${openIssue}/comments`, body: { body: `Still failing: ${runUrl}` } }];
  }
  return [
    {
      method: "POST",
      path: "issues",
      body: {
        title: watchIssueTitle,
        body: [
          `The daily watches failed: ${runUrl}`,
          "",
          "Dependency advisories (NuGet, npm, OSV) or image vulnerabilities (Trivy) changed since the last green run. No change of the code caused it; gates of unrelated changes keep running. Fix by upgrading or pinning the dependency, or by rebuilding on the fixed base image.",
        ].join("\n"),
      },
    },
  ];
}
