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

export interface FlakyTests {
  name: string;
  tests: string[];
}

export function rerunFilterOf(failedTests: readonly string[]): string[] {
  const withoutArguments = (test: string) => (test.includes("(") ? test.slice(0, test.indexOf("(")) : test).trim();
  return [...new Set(failedTests.map(withoutArguments).filter((test) => test.length > 0))].sort((left, right) => left.localeCompare(right));
}

export function flakyTestsOf(firstAttempt: TestRunOutcome, rerun: TestRunOutcome): string[] {
  if (rerun.total === 0 || rerun.failed > 0) {
    return [];
  }
  return rerunFilterOf(firstAttempt.failedTests);
}

export function flakyLogLines(flaky: readonly FlakyTests[]): string[] {
  return flaky.flatMap((run) => run.tests.map((test) => `flaky test: ${run.name}: ${test}`));
}

export interface UnstableTest {
  test: string;
  failedRepetitions: number;
}

export function unstableTestsOf(failedTestsPerRepetition: readonly (readonly string[])[]): UnstableTest[] {
  const failures = new Map<string, number>();
  for (const failed of failedTestsPerRepetition) {
    for (const test of new Set(failed)) {
      failures.set(test, (failures.get(test) ?? 0) + 1);
    }
  }
  return [...failures.entries()]
    .filter(([, count]) => count < failedTestsPerRepetition.length)
    .map(([test, failedRepetitions]) => ({ test, failedRepetitions }))
    .sort((left, right) => right.failedRepetitions - left.failedRepetitions || left.test.localeCompare(right.test));
}

export function stabilityReport(repetitions: number, unstable: readonly UnstableTest[], alwaysFailing: readonly string[]): string {
  const lines = [`${repetitions} repetitions of every unit and grain test project.`];
  if (unstable.length === 0 && alwaysFailing.length === 0) {
    lines.push("No test changed its outcome from one repetition to the next.");
  }
  if (unstable.length > 0) {
    lines.push("Flaky tests (failed in some repetitions only; fix them):", ...unstable.map((entry) => `- ${entry.test}: failed ${entry.failedRepetitions} of ${repetitions}`));
  }
  if (alwaysFailing.length > 0) {
    lines.push("Failing in every repetition:", ...alwaysFailing.map((test) => `- ${test}`));
  }
  return lines.join("\n");
}

export interface FailedDeskTest {
  file: string;
  test: string;
}

export function failedDeskTestsOf(vitestJson: string, root = "/web/"): FailedDeskTest[] {
  let report: { testResults?: { name?: string; assertionResults?: { status?: string; fullName?: string }[] }[] };
  try {
    report = JSON.parse(vitestJson);
  } catch {
    return [];
  }
  return (report.testResults ?? []).flatMap((file) =>
    (file.assertionResults ?? [])
      .filter((assertion) => assertion.status === "failed")
      .map((assertion) => ({ file: (file.name ?? "").replace(root, ""), test: assertion.fullName ?? "unnamed test" })),
  );
}

export function deskFilesToRerun(failed: readonly FailedDeskTest[]): string[] {
  return [...new Set(failed.map((test) => test.file).filter((file) => file.length > 0))].sort((left, right) => left.localeCompare(right));
}

export function lastLines(text: string, count: number): string {
  return text.trimEnd().split("\n").slice(-count).join("\n");
}

export function groupSummary(group: string, passed: boolean, detail: string, outcomes: TestRunOutcome[], flaky: readonly FlakyTests[] = [], notes: readonly string[] = []): string {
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
  const flakyTests = flaky.flatMap((run) => run.tests.map((test) => `- ${run.name}: ${test}`));
  if (flakyTests.length > 0) {
    lines.push("", "⚠️ Flaky tests (failed, then passed when rerun alone; the group stays red until they are fixed):", ...flakyTests);
  }
  if (notes.length > 0) {
    lines.push(...(outcomes.length > 0 || flakyTests.length > 0 ? [""] : []), "Also checked:", ...notes.map((note) => `- ${note}`));
  }
  if (!passed) {
    lines.push("", "```", lastLines(detail, 40), "```");
  }
  return `${lines.join("\n")}\n`;
}

interface FailedCommand {
  cmd: string[];
  exitCode: number;
  stdout: string;
  stderr: string;
}

const longestCommandTold = 300;
const linesOfEachOutput = 18;
const charactersOfEachOutput = 10_000;

const isFailedCommand = (failure: unknown): failure is Error & FailedCommand => failure instanceof Error && "cmd" in failure && Array.isArray(failure.cmd) && "exitCode" in failure;

export function failureTold(failure: unknown): string {
  if (!isFailedCommand(failure)) {
    return failure instanceof Error ? failure.message : String(failure);
  }
  const outputs = [failure.stdout, failure.stderr].map((output) => lastLines(output, linesOfEachOutput).trim().slice(-charactersOfEachOutput)).filter((output) => output !== "");
  const command = failure.cmd.join(" ").replaceAll("\n", " ").slice(0, longestCommandTold);
  return [...outputs, `exit code ${failure.exitCode} of: ${command}`].join("\n");
}
