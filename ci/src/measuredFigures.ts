export interface MeasuredFigure {
  kind: "api-answers" | "scenarios" | "startup-kilobytes";
  name: string;
  value: number;
  outOf?: number;
}

const announcedDocument = /Answers of (\S+) against its document/;
const generatedRequests = /^\s*(\d+) generated, (\d+) passed/;
const startupWeight = /^(\S+) startup JavaScript ([\d.]+) KB gzip \(budget ([\d.]+)\)$/;

export function answersOfTheApis(output: string): MeasuredFigure[] {
  const figures: MeasuredFigure[] = [];
  let document = "";
  for (const line of output.split("\n")) {
    document = announcedDocument.exec(line)?.[1] ?? document;
    const [, generated, passed] = generatedRequests.exec(line) ?? [];
    if (document && generated && passed) {
      figures.push({ kind: "api-answers", name: document, value: Number(passed), outOf: Number(generated) });
    }
  }
  return figures;
}

export function scenariosListed(listed: string): MeasuredFigure {
  const total = /^Total: (\d+) tests? in \d+ files?$/m.exec(listed)?.[1];
  if (!total) {
    throw new Error(`the end-to-end scenarios could not be counted:\n${listed}`);
  }
  return { kind: "scenarios", name: "end-to-end", value: Number(total) };
}

export function startupWeightsOf(output: string): MeasuredFigure[] {
  return output.split("\n").flatMap((line) => {
    const [, page, kilobytes, budget] = startupWeight.exec(line.trim()) ?? [];
    return page && kilobytes && budget ? [{ kind: "startup-kilobytes" as const, name: page, value: Number(kilobytes), outOf: Number(budget) }] : [];
  });
}

export function noteOf({ kind, name, value, outOf }: MeasuredFigure): string {
  if (kind === "api-answers") {
    return `Schemathesis: ${name}, ${outOf} requests, ${value} answered as documented.`;
  }
  return kind === "scenarios" ? `End-to-end scenarios: ${value}, each with a tag that says when it runs.` : `Page weight: ${name}, ${value} KB at start for a budget of ${outOf}.`;
}
