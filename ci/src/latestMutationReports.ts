export interface ReportArtifact {
  name: string;
  runId: number;
  createdAt: string;
}

const mutationArtifact = /^reports-(desk-)?mutation/;

export function mutationArtifactsOldestFirst(artifacts: readonly ReportArtifact[]): ReportArtifact[] {
  return artifacts.filter(({ name }) => mutationArtifact.test(name)).sort((left, right) => left.createdAt.localeCompare(right.createdAt));
}
