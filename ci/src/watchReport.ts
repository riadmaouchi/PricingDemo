export const watchIssueTitle = "Watches: an advisory or an image vulnerability needs attention";

export type GitHubRequest = { method: "POST" | "PATCH"; path: string; body: Record<string, string> };

export type OpenIssue = { number: number; title: string; pull_request?: unknown };

export const redMainIssueTitle = "main is red: a merged change broke a check";

export function openIssueTitled(openIssues: OpenIssue[], title: string): number | undefined {
  return openIssues.find((issue) => issue.title === title && issue.pull_request === undefined)?.number;
}

export function openWatchIssueOf(openIssues: OpenIssue[]): number | undefined {
  return openIssueTitled(openIssues, watchIssueTitle);
}

export function redMainRequests(mainPassed: boolean, openIssue: number | undefined, runUrl: string, commit: string): GitHubRequest[] {
  if (mainPassed) {
    return openIssue === undefined
      ? []
      : [
          { method: "POST", path: `issues/${openIssue}/comments`, body: { body: `main is green again at ${commit}: ${runUrl}` } },
          { method: "PATCH", path: `issues/${openIssue}`, body: { state: "closed" } },
        ];
  }
  if (openIssue !== undefined) {
    return [{ method: "POST", path: `issues/${openIssue}/comments`, body: { body: `Still red at ${commit}: ${runUrl}` } }];
  }
  return [
    {
      method: "POST",
      path: "issues",
      body: {
        title: redMainIssueTitle,
        body: [
          `The checks of main failed at ${commit}: ${runUrl}`,
          "",
          "Two pull requests, each green against an older main, can break main together. Fix main before merging anything else; this issue closes itself at the next green run of main.",
        ].join("\n"),
      },
    },
  ];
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
