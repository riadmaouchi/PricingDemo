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
