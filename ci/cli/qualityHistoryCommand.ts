import { existsSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { median } from "../budget/stageBudget.ts";
import type { MeasuredFigure } from "../src/measuredFigures.ts";
import { type FinishedRun, lastMeasureOfEachDay, medianMinutesOfEachDay, publishedHistoryIn, type QualityHistory, type RepositoryScore, withFiguresOf, withMeasureOf } from "../src/qualityHistory.ts";

const [siteDirectory = "site", publishedSite = "https://riadmaouchi.github.io/PricingDemo/", analysedProject = "riadmaouchi_PricingDemo", ...reportDirectories] = process.argv.slice(2);
const { GITHUB_REPOSITORY: repository, GITHUB_TOKEN: token } = process.env;
const historyPath = "history/quality.json";
const daysOfRuns = 30;
const pagesGitHubGives = 10;
const agent = { "User-Agent": "pricing-platform-ci" };
const now = new Date();

const read = async (url: string, headers: Record<string, string> = {}) => {
  const answered = await fetch(url, { headers: { ...agent, ...headers }, signal: AbortSignal.timeout(30_000) });
  if (!answered.ok) {
    throw new Error(`${new URL(url).host} answered ${answered.status}`);
  }
  return answered.json();
};

const orNothing = async <Measure>(name: string, measures: Promise<Measure[]>): Promise<Measure[]> => {
  try {
    return await measures;
  } catch (unread) {
    console.log(`${name} left out: ${unread instanceof Error ? unread.message : String(unread)}`);
    return [];
  }
};

const coverageOfMain = async () => {
  const answer = await read(`https://sonarcloud.io/api/measures/search_history?component=${analysedProject}&metrics=coverage&ps=1000`);
  return lastMeasureOfEachDay(answer.measures[0].history);
};

const pullRequestRuns = async (): Promise<FinishedRun[]> => {
  const since = new Date(now.getTime() - daysOfRuns * 24 * 3_600_000).toISOString().slice(0, 10);
  const runs: FinishedRun[] = [];
  for (let page = 1; page <= pagesGitHubGives; page++) {
    const answer = await read(
      `https://api.github.com/repos/${repository}/actions/workflows/ci.yml/runs?event=pull_request&status=success&created=>=${since}&per_page=100&page=${page}`,
      { Authorization: `Bearer ${token}`, Accept: "application/vnd.github+json" },
    );
    const listed = answer.workflow_runs as { run_started_at: string; updated_at: string }[];
    runs.push(...listed.map((run) => ({ startedAt: run.run_started_at, endedAt: run.updated_at })));
    if (listed.length < 100) {
      break;
    }
  }
  return runs;
};

const scoreOfTheRepository = async (): Promise<RepositoryScore[]> => {
  const answer = (await read(`https://api.scorecard.dev/projects/github.com/${repository}`)) as { score: number; date: string };
  return [{ score: answer.score, day: answer.date.slice(0, 10) }];
};

const measuredFigures = reportDirectories
  .map((directory) => join(directory, "figures.json"))
  .filter((path) => existsSync(path))
  .flatMap((path) => JSON.parse(readFileSync(path, "utf8")) as MeasuredFigure[]);
const cockpitPage = "index.html";
const cockpitWeight = measuredFigures.find(({ kind, name }) => kind === "startup-kilobytes" && name === cockpitPage)?.value ?? null;
const today = now.toISOString().slice(0, 10);
const published = await fetch(new URL(historyPath, publishedSite), { headers: agent, signal: AbortSignal.timeout(30_000) });
const kept = publishedHistoryIn({ status: published.status, body: await published.text() });
const [coverage, runs, scores] = await Promise.all([orNothing("coverage", coverageOfMain()), orNothing("durations of the CI", pullRequestRuns()), orNothing("score of the repository", scoreOfTheRepository())]);
const { figures } = JSON.parse(readFileSync(join(siteDirectory, "src", "data", "site.json"), "utf8")) as { figures: { mutationScore: number | null } };
const history: QualityHistory = {
  mutationScore: withMeasureOf(today, figures.mutationScore, kept.mutationScore),
  coverage,
  pullRequestMinutes: medianMinutesOfEachDay(runs, median),
  cockpitKilobytes: withMeasureOf(today, cockpitWeight, kept.cockpitKilobytes),
  latestFigures: withFiguresOf(today, measuredFigures, kept.latestFigures),
  repositoryScore: scores[0] ?? kept.repositoryScore,
};

for (const path of [join(siteDirectory, "src", "data", "history.json"), join(siteDirectory, "public", historyPath)]) {
  mkdirSync(dirname(path), { recursive: true });
  writeFileSync(path, `${JSON.stringify(history, null, 2)}\n`);
}
console.log(`quality history: ${history.mutationScore.length} days of mutation score, ${coverage.length} of coverage, ${history.pullRequestMinutes.length} of CI durations, ${measuredFigures.length} figures of the short checks, score of the repository ${history.repositoryScore?.score ?? "not published"}`);
