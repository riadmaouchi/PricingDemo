export const watchIssueTitle = "Watches: an advisory or an image vulnerability needs attention";

export const weeklySchedule = "0 3 * * 1";

export type GitHubRequest = { method: "POST" | "PATCH"; path: string; body: Record<string, string> };

export type OpenIssue = { number: number; title: string; pull_request?: unknown };

export const redMainIssueTitle = "main is red: a merged change broke a check";

export function openIssueTitled(openIssues: OpenIssue[], title: string): number | undefined {
  return openIssues.find((issue) => issue.title === title && issue.pull_request === undefined)?.number;
}

export function openWatchIssueOf(openIssues: OpenIssue[]): number | undefined {
  return openIssueTitled(openIssues, watchIssueTitle);
}

export const weeklyRunIssueTitle = "The weekly run failed: a check no change runs is red";

type FollowedRuns = { title: string; opening: string[]; stillFailing: string; passingAgain: string };

export function requestsFollowing(runs: FollowedRuns, passed: boolean, openIssue: number | undefined): GitHubRequest[] {
  if (passed) {
    return openIssue === undefined
      ? []
      : [
          { method: "POST", path: `issues/${openIssue}/comments`, body: { body: runs.passingAgain } },
          { method: "PATCH", path: `issues/${openIssue}`, body: { state: "closed" } },
        ];
  }
  if (openIssue !== undefined) {
    return [{ method: "POST", path: `issues/${openIssue}/comments`, body: { body: runs.stillFailing } }];
  }
  return [{ method: "POST", path: "issues", body: { title: runs.title, body: runs.opening.join("\n\n") } }];
}

export function redMainRuns(runUrl: string, commit: string): FollowedRuns {
  return {
    title: redMainIssueTitle,
    opening: [
      `The checks of main failed at ${commit}: ${runUrl}`,
      "Two pull requests, each green against an older main, can break main together. Fix main before merging anything else; this issue closes itself at the next green run of main.",
    ],
    stillFailing: `Still red at ${commit}: ${runUrl}`,
    passingAgain: `main is green again at ${commit}: ${runUrl}`,
  };
}

export function weeklyRuns(runUrl: string, commit: string): FollowedRuns {
  return {
    title: weeklyRunIssueTitle,
    opening: [
      `The weekly run of main failed at ${commit}: ${runUrl}`,
      "It runs what no change runs: the unit tests a year ahead, each suite three times, the whole mutation. A test that fails a year ahead will fail for everyone on its date. A green push does not run these checks, so only the next green weekly run closes this issue.",
    ],
    stillFailing: `The weekly run still fails at ${commit}: ${runUrl}`,
    passingAgain: `The weekly run passes again at ${commit}: ${runUrl}`,
  };
}

export function mainRunsOf(schedule: string, runUrl: string, commit: string): FollowedRuns {
  return schedule === weeklySchedule ? weeklyRuns(runUrl, commit) : redMainRuns(runUrl, commit);
}

export function watchReportRequests(watchesPassed: boolean, openIssue: number | undefined, runUrl: string): GitHubRequest[] {
  const watches: FollowedRuns = {
    title: watchIssueTitle,
    opening: [
      `The daily watches failed: ${runUrl}`,
      "Dependency advisories (NuGet, npm, OSV) or image vulnerabilities (Trivy) changed since the last green run. No change of the code caused it; gates of unrelated changes keep running. Fix by upgrading or pinning the dependency, or by rebuilding on the fixed base image.",
    ],
    stillFailing: `Still failing: ${runUrl}`,
    passingAgain: `Watches are green again: ${runUrl}`,
  };
  return requestsFollowing(watches, watchesPassed, openIssue);
}
