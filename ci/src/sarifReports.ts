export interface ScannerReport {
  name: string;
  sarif: string;
}

interface SarifRun {
  automationDetails?: { id?: string };
  [property: string]: unknown;
}

interface SarifLog {
  version?: string;
  $schema?: string;
  runs?: SarifRun[];
}

export function mergedSarif(reports: ScannerReport[]): string | undefined {
  const runs = reports.flatMap(({ name, sarif }) => {
    const log = JSON.parse(sarif) as SarifLog;
    return (log.runs ?? []).map((run, index) => ({
      ...run,
      automationDetails: { ...run.automationDetails, id: index === 0 ? `${name}/` : `${name}-${index + 1}/` },
    }));
  });
  if (runs.length === 0) {
    return undefined;
  }
  return JSON.stringify({ version: "2.1.0", $schema: "https://json.schemastore.org/sarif-2.1.0.json", runs });
}
