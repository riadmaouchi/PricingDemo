export interface TestRunOutcome {
  name: string;
  total: number;
  passed: number;
  failed: number;
  failedTests: string[];
}

const attributeOf = (element: string, attribute: string) => new RegExp(String.raw`\b${attribute}="([^"]*)"`).exec(element)?.[1];

export function outcomeOfTrx(name: string, trx: string): TestRunOutcome {
  const counters = /<Counters\b[^>]*>/.exec(trx)?.[0] ?? "";
  const count = (attribute: string) => Number(attributeOf(counters, attribute) ?? 0);
  const failedTests = [...trx.matchAll(/<UnitTestResult\b[^>]*>/g)]
    .map((match) => match[0])
    .filter((result) => attributeOf(result, "outcome") === "Failed")
    .map((result) => attributeOf(result, "testName") ?? "unnamed test");
  return { name, total: count("total"), passed: count("passed"), failed: count("failed"), failedTests };
}

export function lastLines(text: string, count: number): string {
  return text.trimEnd().split("\n").slice(-count).join("\n");
}

export function groupSummary(group: string, passed: boolean, detail: string, outcomes: TestRunOutcome[]): string {
  const lines = [`### ${passed ? "✅" : "❌"} ${group}`, ""];
  if (outcomes.length > 0) {
    const total = outcomes.reduce((sum, outcome) => sum + outcome.total, 0);
    const failed = outcomes.reduce((sum, outcome) => sum + outcome.failed, 0);
    lines.push(`${total} tests in ${outcomes.length} runs, ${failed} failed.`, "", "| Run | Tests | Passed | Failed |", "|---|---:|---:|---:|");
    for (const outcome of [...outcomes].sort((left, right) => right.failed - left.failed || left.name.localeCompare(right.name))) {
      lines.push(`| ${outcome.name} | ${outcome.total} | ${outcome.passed} | ${outcome.failed} |`);
    }
    const failedTests = outcomes.flatMap((outcome) => outcome.failedTests.map((test) => `- ${outcome.name}: ${test}`));
    if (failedTests.length > 0) {
      lines.push("", "Failed tests:", ...failedTests);
    }
  }
  if (!passed) {
    lines.push("", "```", lastLines(detail, 40), "```");
  }
  return `${lines.join("\n")}\n`;
}
