export interface FinishedJob {
  name: string;
  startedAt: string;
  completedAt: string;
}

export interface GroupOverBudget {
  group: string;
  medianMinutes: number;
  budgetMinutes: number;
  runs: number;
}

const checkGroupName = /^check \((?<group>[\w-]+)\)$/;

export function groupOf(jobName: string): string {
  return checkGroupName.exec(jobName)?.groups?.group ?? jobName;
}

export function median(values: number[]): number {
  const sorted = [...values].sort((left, right) => left - right);
  const middle = Math.floor(sorted.length / 2);
  return sorted.length % 2 === 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
}

export function minutesOf(job: FinishedJob): number {
  return (Date.parse(job.completedAt) - Date.parse(job.startedAt)) / 60_000;
}

export function groupsOverBudget(jobs: FinishedJob[], budget: Record<string, number>): GroupOverBudget[] {
  const minutesByGroup = new Map<string, number[]>();
  for (const job of jobs) {
    const group = groupOf(job.name);
    minutesByGroup.set(group, [...(minutesByGroup.get(group) ?? []), minutesOf(job)]);
  }
  return [...minutesByGroup.entries()]
    .filter(([group]) => group in budget)
    .map(([group, minutes]) => ({ group, medianMinutes: Math.round(median(minutes) * 10) / 10, budgetMinutes: budget[group], runs: minutes.length }))
    .filter((measured) => measured.medianMinutes > measured.budgetMinutes)
    .sort((left, right) => right.medianMinutes / right.budgetMinutes - left.medianMinutes / left.budgetMinutes);
}

export function budgetReport(overBudget: GroupOverBudget[], unbudgeted: string[]): string {
  const lines = overBudget.map((measured) => `- ${measured.group}: median ${measured.medianMinutes} min over ${measured.runs} pull request runs, budget ${measured.budgetMinutes} min`);
  const missing = unbudgeted.map((group) => `- ${group}: no budget in ci/stage-budget.json`);
  return lines.length + missing.length === 0 ? "Every CI group of the week stayed within its budget." : ["CI groups above their budget this week:", ...lines, ...missing].join("\n");
}

export function unbudgetedGroups(jobs: FinishedJob[], budget: Record<string, number>, currentGroups: readonly string[]): string[] {
  return [...new Set(jobs.map((job) => groupOf(job.name)))].filter((group) => currentGroups.includes(group) && !(group in budget)).sort((left, right) => left.localeCompare(right));
}

export interface RunnerMinutes {
  group: string;
  minutes: number;
  jobs: number;
}

export function runnerMinutesByGroup(jobs: FinishedJob[]): RunnerMinutes[] {
  const byGroup = new Map<string, RunnerMinutes>();
  for (const job of jobs) {
    const group = groupOf(job.name);
    const held = byGroup.get(group) ?? { group, minutes: 0, jobs: 0 };
    byGroup.set(group, { group, minutes: held.minutes + Math.max(1, Math.ceil(minutesOf(job))), jobs: held.jobs + 1 });
  }
  return [...byGroup.values()].sort((left, right) => right.minutes - left.minutes || left.group.localeCompare(right.group));
}

export function runnerMinutesReport(byGroup: RunnerMinutes[]): string {
  if (byGroup.length === 0) {
    return "No CI job ran this week.";
  }
  const total = byGroup.reduce((sum, row) => sum + row.minutes, 0);
  const lines = byGroup.map((row) => `- ${row.group}: ${row.minutes} min over ${row.jobs} job(s), ${Math.round((row.minutes / total) * 100)} %`);
  return [`Runner minutes of the week, every CI run and outcome (${total} min, each job rounded up to the minute as GitHub counts it):`, ...lines].join("\n");
}
