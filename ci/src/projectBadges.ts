export interface Badge {
  schemaVersion: 1;
  label: string;
  message: string;
  color: string;
}

export interface MutationTally {
  project: string;
  detected: number;
  undetected: number;
}

const detectedStatuses = new Set(["Killed", "Timeout"]);
const undetectedStatuses = new Set(["Survived", "NoCoverage"]);

interface MutationReport {
  files: Record<string, { mutants: { status: string }[] }>;
}

export function mutationTallyOf(project: string, report: MutationReport): MutationTally {
  const statuses = Object.values(report.files).flatMap((file) => file.mutants.map((mutant) => mutant.status));
  return {
    project,
    detected: statuses.filter((status) => detectedStatuses.has(status)).length,
    undetected: statuses.filter((status) => undetectedStatuses.has(status)).length,
  };
}

export function mutationScoreOf(tallies: readonly MutationTally[]): number | null {
  const detected = tallies.reduce((sum, tally) => sum + tally.detected, 0);
  const tested = detected + tallies.reduce((sum, tally) => sum + tally.undetected, 0);
  return tested === 0 ? null : Math.round((detected / tested) * 1000) / 10;
}

export function mutationScoresByContext(tallies: readonly MutationTally[], contextOf: (project: string) => string): Record<string, number> {
  const byContext = new Map<string, MutationTally[]>();
  for (const tally of tallies) {
    const context = contextOf(tally.project);
    byContext.set(context, [...(byContext.get(context) ?? []), tally]);
  }
  const scores: Record<string, number> = {};
  for (const [context, contextTallies] of byContext) {
    const score = mutationScoreOf(contextTallies);
    if (score !== null) {
      scores[context] = score;
    }
  }
  return scores;
}

export function colourOf(score: number): string {
  if (score >= 90) {
    return "brightgreen";
  }
  if (score >= 80) {
    return "green";
  }
  return score >= 60 ? "yellow" : "orange";
}

export function rulesBadge(rules: number, broken: number): Badge {
  return {
    schemaVersion: 1,
    label: "rules proved",
    message: broken === 0 ? `${rules.toLocaleString("en")}` : `${(rules - broken).toLocaleString("en")} / ${rules.toLocaleString("en")}`,
    color: broken === 0 ? "brightgreen" : "red",
  };
}

export function mutationBadge(score: number): Badge {
  return { schemaVersion: 1, label: "mutation score", message: `${score.toFixed(1)} %`, color: colourOf(score) };
}
