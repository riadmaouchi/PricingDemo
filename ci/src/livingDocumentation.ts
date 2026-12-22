export type RuleOutcome = "passed" | "failed" | "skipped";

export type TestKind = "unit" | "integration" | "contract" | "scenario" | "desk";

export interface TestResult {
  context: string;
  kind: TestKind;
  topic: string;
  test: string;
  outcome: RuleOutcome;
}

export interface Rule {
  sentence: string;
  outcome: RuleOutcome;
  examples: number;
  kind: TestKind;
}

export interface Topic {
  name: string;
  rules: Rule[];
}

export interface Context {
  name: string;
  topics: Topic[];
}

const releaseTag = /^v(\d+)\.(\d+)\.(\d+)$/;

export function releasesNewestFirst(names: readonly string[]): string[] {
  const versionOf = (name: string) => (releaseTag.exec(name) ?? []).slice(1).map(Number);
  return names
    .filter((name) => releaseTag.test(name))
    .sort((left, right) => {
      const [leftVersion, rightVersion] = [versionOf(left), versionOf(right)];
      return (rightVersion[0] ?? 0) - (leftVersion[0] ?? 0) || (rightVersion[1] ?? 0) - (leftVersion[1] ?? 0) || (rightVersion[2] ?? 0) - (leftVersion[2] ?? 0);
    });
}

const attributeOf = (element: string, attribute: string) => new RegExp(String.raw`\b${attribute}="([^"]*)"`).exec(element)?.[1];

const decoded = (text: string) =>
  text
    .replaceAll("&lt;", "<")
    .replaceAll("&gt;", ">")
    .replaceAll("&quot;", '"')
    .replaceAll("&apos;", "'")
    .replaceAll("&#39;", "'")
    .replaceAll("&amp;", "&");

const ordinal = (left: string, right: string) => left.localeCompare(right, "en");

export function contextOf(project: string): string {
  return project.split(".")[0] ?? project;
}

export function kindOf(project: string): TestKind {
  if (project.endsWith(".IntegrationTests")) {
    return "integration";
  }
  if (project.endsWith(".ContractTests")) {
    return "contract";
  }
  if (project.endsWith(".Scenarios.Tests")) {
    return "scenario";
  }
  return "unit";
}

export function sentenceOf(name: string): string {
  const words = name.replaceAll("_", " ").replaceAll(/\s+/g, " ").trim();
  return words.length === 0 ? words : words[0].toUpperCase() + words.slice(1);
}

function wordsOf(pascalCase: string): string {
  return pascalCase
    .replaceAll(/([a-z0-9])([A-Z])/g, "$1 $2")
    .replaceAll(/([A-Z]+)([A-Z][a-z])/g, "$1 $2")
    .split(" ")
    .map((word) => (word.length > 1 && word === word.toUpperCase() ? word : word.toLowerCase()))
    .join(" ");
}

export function topicOf(className: string): string {
  const type = className.split(".").pop() ?? className;
  const subject = type.replace(/Tests?$/, "").replace(/^\w+?\+/, "");
  return sentenceOf(wordsOf(subject));
}

function outcomeOf(outcome: string | undefined): RuleOutcome {
  if (outcome === "Passed") {
    return "passed";
  }
  if (outcome === "Failed" || outcome === "Error" || outcome === "Timeout" || outcome === "Aborted") {
    return "failed";
  }
  return "skipped";
}

export function resultsOfTrx(project: string, trx: string): TestResult[] {
  return [...trx.matchAll(/<UnitTestResult\b[^>]*>/g)].flatMap((match) => {
    const testName = decoded(attributeOf(match[0], "testName") ?? "");
    const withoutArguments = testName.split("(")[0] ?? testName;
    const methodStart = withoutArguments.lastIndexOf(".");
    if (methodStart < 0) {
      return [];
    }
    return [
      {
        context: contextOf(project),
        kind: kindOf(project),
        topic: topicOf(withoutArguments.slice(0, methodStart)),
        test: withoutArguments.slice(methodStart + 1),
        outcome: outcomeOf(attributeOf(match[0], "outcome")),
      },
    ];
  });
}

export function resultsOfJUnit(context: string, junit: string): TestResult[] {
  return [...junit.matchAll(/<testcase\b([^>]*?)(?:\/>|>([\s\S]*?)<\/testcase>)/g)].map((match) => {
    const attributes = match[1] ?? "";
    const body = match[2] ?? "";
    const path = decoded(attributeOf(attributes, "name") ?? "").split(" > ");
    const test = path.pop() ?? "";
    const file = decoded(attributeOf(attributes, "classname") ?? "");
    const fileTopic = sentenceOf(wordsOf((file.split("/").pop() ?? file).replace(/\.test\.tsx?$/, "")));
    let outcome: RuleOutcome = "passed";
    if (/<(failure|error)\b/.test(body)) {
      outcome = "failed";
    } else if (/<skipped\b/.test(body)) {
      outcome = "skipped";
    }
    return { context, kind: "desk", topic: sentenceOf(path[0] ?? fileTopic), test: sentenceOf(test), outcome };
  });
}

function worstOf(left: RuleOutcome, right: RuleOutcome): RuleOutcome {
  if (left === "failed" || right === "failed") {
    return "failed";
  }
  return left === "passed" || right === "passed" ? "passed" : "skipped";
}

export function livingDocumentation(results: readonly TestResult[]): Context[] {
  const contexts = new Map<string, Map<string, Map<string, Rule>>>();
  for (const result of results) {
    const topics = contexts.get(result.context) ?? new Map<string, Map<string, Rule>>();
    contexts.set(result.context, topics);
    const rules = topics.get(result.topic) ?? new Map<string, Rule>();
    topics.set(result.topic, rules);
    const sentence = sentenceOf(result.test);
    const known = rules.get(sentence);
    rules.set(
      sentence,
      known
        ? { ...known, outcome: worstOf(known.outcome, result.outcome), examples: known.examples + 1 }
        : { sentence, outcome: result.outcome, examples: 1, kind: result.kind },
    );
  }
  return [...contexts.entries()]
    .sort(([left], [right]) => ordinal(left, right))
    .map(([name, topics]) => ({
      name,
      topics: [...topics.entries()]
        .sort(([left], [right]) => ordinal(left, right))
        .map(([topic, rules]) => ({ name: topic, rules: [...rules.values()].sort((left, right) => ordinal(left.sentence, right.sentence)) })),
    }));
}

export interface Tally {
  rules: number;
  passed: number;
  failed: number;
  skipped: number;
}

export function tallyOf(contexts: readonly Context[]): Tally {
  const rules = contexts.flatMap((context) => context.topics.flatMap((topic) => topic.rules));
  return {
    rules: rules.length,
    passed: rules.filter((rule) => rule.outcome === "passed").length,
    failed: rules.filter((rule) => rule.outcome === "failed").length,
    skipped: rules.filter((rule) => rule.outcome === "skipped").length,
  };
}

export const displayNameOf = (context: string) => sentenceOf(wordsOf(context));
