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

export interface Provenance {
  commit: string;
  generatedAt: string;
  repository: string;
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

const escaped = (text: string) =>
  text.replaceAll("&", "&amp;").replaceAll("<", "&lt;").replaceAll(">", "&gt;").replaceAll('"', "&quot;");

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

const outcomeMarks: Record<RuleOutcome, string> = { passed: "✓", failed: "✗", skipped: "–" };

const anchorOf = (name: string) => name.toLowerCase().replaceAll(/[^a-z0-9]+/g, "-");

function ruleLine(rule: Rule): string {
  const examples = rule.examples > 1 ? ` <span class="examples">${rule.examples} examples</span>` : "";
  const kind = rule.kind === "unit" || rule.kind === "desk" ? "" : ` <span class="kind">${rule.kind}</span>`;
  return `<li class="rule ${rule.outcome}"><span class="mark" aria-label="${rule.outcome}">${outcomeMarks[rule.outcome]}</span> ${escaped(rule.sentence)}${examples}${kind}</li>`;
}

export function renderedPage(contexts: readonly Context[], provenance: Provenance): string {
  const tally = tallyOf(contexts);
  const navigation = contexts
    .map((context) => `<a href="#${anchorOf(context.name)}">${escaped(context.name)} <span>${tallyOf([context]).rules}</span></a>`)
    .join("");
  const sections = contexts
    .map((context) => {
      const contextTally = tallyOf([context]);
      const topics = context.topics
        .map(
          (topic) =>
            `<details${topic.rules.some((rule) => rule.outcome === "failed") ? " open" : ""}><summary>${escaped(topic.name)} <span>${topic.rules.length}</span></summary><ul>${topic.rules.map(ruleLine).join("")}</ul></details>`,
        )
        .join("");
      return `<section id="${anchorOf(context.name)}"><h2>${escaped(context.name)}</h2><p class="tally">${contextTally.rules} rules · ${contextTally.passed} hold${contextTally.failed > 0 ? ` · <strong>${contextTally.failed} broken</strong>` : ""}</p>${topics}</section>`;
    })
    .join("");
  const commitLink = `https://github.com/${provenance.repository}/commit/${provenance.commit}`;
  return `<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>Pricing platform rules</title>
<style>
:root { --text: #1c2024; --muted: #60646c; --surface: #ffffff; --panel: #f6f7f9; --border: #e0e1e6; --passed: #1a7f37; --failed: #cf222e; --accent: #0b5cad; }
@media (prefers-color-scheme: dark) { :root { --text: #edeef0; --muted: #a0a4ab; --surface: #111316; --panel: #1a1d21; --border: #2e3238; --passed: #3fb950; --failed: #ff7b72; --accent: #58a6ff; } }
* { box-sizing: border-box; }
body { margin: 0; background: var(--surface); color: var(--text); font: 15px/1.5 system-ui, -apple-system, "Segoe UI", sans-serif; }
header, main { max-width: 960px; margin: 0 auto; padding: 0 16px; }
header { padding-top: 32px; }
h1 { margin: 0 0 4px; font-size: 1.6rem; }
.provenance, .tally, summary span, nav a span, .examples, .kind { color: var(--muted); }
.provenance a { color: var(--accent); }
.summary { display: flex; gap: 24px; margin: 16px 0; font-variant-numeric: tabular-nums; }
.summary strong { display: block; font-size: 1.4rem; }
nav { display: flex; flex-wrap: wrap; gap: 8px; margin: 16px 0 8px; }
nav a { padding: 4px 10px; border: 1px solid var(--border); border-radius: 999px; color: var(--text); text-decoration: none; background: var(--panel); }
section { margin: 32px 0; }
h2 { margin: 0; font-size: 1.25rem; border-bottom: 1px solid var(--border); padding-bottom: 4px; }
details { border: 1px solid var(--border); border-radius: 8px; margin: 8px 0; background: var(--panel); }
summary { cursor: pointer; padding: 8px 12px; font-weight: 600; }
ul { list-style: none; margin: 0; padding: 0 12px 10px; }
.rule { padding: 3px 0; }
.mark { display: inline-block; width: 1.2em; font-weight: 700; }
.passed .mark { color: var(--passed); }
.failed { color: var(--failed); }
.skipped { color: var(--muted); }
.examples, .kind { font-size: 0.85em; margin-left: 6px; }
.kind { border: 1px solid var(--border); border-radius: 4px; padding: 0 4px; }
</style>
</head>
<body>
<header>
<h1>Pricing platform rules</h1>
<p class="provenance">Every rule below is a test of the platform, read from its name and run by the CI on commit <a href="${commitLink}">${escaped(provenance.commit.slice(0, 8))}</a>, ${escaped(provenance.generatedAt)}.</p>
<div class="summary"><div><strong>${tally.rules}</strong>rules</div><div><strong>${tally.passed}</strong>hold</div><div><strong>${tally.failed}</strong>broken</div><div><strong>${contexts.length}</strong>contexts</div></div>
<nav>${navigation}</nav>
</header>
<main>${sections}</main>
</body>
</html>
`;
}
