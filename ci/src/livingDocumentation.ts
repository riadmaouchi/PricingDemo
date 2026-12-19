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
  release?: string;
  releases?: readonly string[];
  mutationScores?: Readonly<Record<string, number>>;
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

const contextIcons: Record<string, string> = {
  Architecture: "🏛️",
  Desk: "🖥️",
  Gateway: "🛡️",
  Instruments: "📚",
  MarketData: "📡",
  Messaging: "📨",
  Positions: "📒",
  Pricing: "⚙️",
  PricingParameters: "🎛️",
  Quoting: "💬",
  RequestHistory: "🗂️",
};

const kindLabels: Record<TestKind, string> = { unit: "unit", integration: "integration", contract: "contract", scenario: "scenario", desk: "desk" };

const anchorOf = (name: string) => name.toLowerCase().replaceAll(/[^a-z0-9]+/g, "-");

export const displayNameOf = (context: string) => sentenceOf(wordsOf(context));

const rulesCount = (count: number) => `${count} ${count === 1 ? "rule" : "rules"}`;

const percentOf = (part: number, whole: number) => (whole === 0 ? 0 : Math.round((part / whole) * 1000) / 10);

function ruleLine(rule: Rule): string {
  const examples = rule.examples > 1 ? `<span class="badge examples">${rule.examples} examples</span>` : "";
  const kind = rule.kind === "unit" || rule.kind === "desk" ? "" : `<span class="badge kind-${rule.kind}">${kindLabels[rule.kind]}</span>`;
  return `<li class="rule ${rule.outcome}" data-text="${escaped(rule.sentence.toLowerCase())}"><span class="mark" aria-label="${rule.outcome}">${outcomeMarks[rule.outcome]}</span><span class="sentence">${escaped(rule.sentence)}</span>${examples}${kind}</li>`;
}

function kindsOf(contexts: readonly Context[]): [TestKind, number][] {
  const counts = new Map<TestKind, number>();
  for (const rule of contexts.flatMap((context) => context.topics.flatMap((topic) => topic.rules))) {
    counts.set(rule.kind, (counts.get(rule.kind) ?? 0) + 1);
  }
  return [...counts.entries()].sort(([, left], [, right]) => right - left);
}

const brokenNoteOf = (failed: number) => (failed > 0 ? ` · ${failed} broken` : "");

const strongBrokenNoteOf = (failed: number) => (failed > 0 ? ` · <strong>${failed} broken</strong>` : "");

const openWhen = (broken: boolean) => (broken ? " open" : "");

const page = `
:root { --text: #0f172a; --muted: #64748b; --surface: #f8fafc; --card: #ffffff; --border: #e2e8f0; --passed: #16a34a; --passed-soft: #dcfce7; --failed: #dc2626; --failed-soft: #fee2e2; --skipped: #94a3b8; --accent: #4f46e5; --accent-soft: #eef2ff; --shadow: 0 1px 2px rgb(15 23 42 / 6%), 0 4px 16px rgb(15 23 42 / 6%); }
@media (prefers-color-scheme: dark) { :root { --text: #e2e8f0; --muted: #94a3b8; --surface: #0b1120; --card: #111827; --border: #1f2937; --passed: #4ade80; --passed-soft: #052e16; --failed: #f87171; --failed-soft: #450a0a; --skipped: #64748b; --accent: #818cf8; --accent-soft: #1e1b4b; --shadow: 0 1px 2px rgb(0 0 0 / 40%), 0 4px 16px rgb(0 0 0 / 30%); } }
* { box-sizing: border-box; }
html { scroll-behavior: smooth; }
body { margin: 0; background: var(--surface); color: var(--text); font: 15px/1.55 Inter, system-ui, -apple-system, "Segoe UI", sans-serif; }
.hero { background: linear-gradient(135deg, #312e81 0%, #4f46e5 45%, #7c3aed 100%); color: #fff; padding: 48px 16px 88px; }
.hero-inner, main { max-width: 1120px; margin: 0 auto; }
.hero h1 { margin: 0 0 8px; font-size: clamp(1.8rem, 4vw, 2.6rem); letter-spacing: -0.02em; }
.hero p { margin: 0; max-width: 720px; color: rgb(255 255 255 / 85%); }
.hero .releases { margin-top: 12px; }
.chip { display: inline-flex; gap: 6px; align-items: center; margin-top: 16px; padding: 4px 12px; border-radius: 999px; background: rgb(255 255 255 / 14%); color: #fff; font-size: 0.85rem; text-decoration: none; }
main { padding: 0 16px 64px; margin-top: -56px; }
.kpis { display: grid; grid-template-columns: repeat(auto-fit, minmax(180px, 1fr)); gap: 16px; }
.card { background: var(--card); border: 1px solid var(--border); border-radius: 16px; box-shadow: var(--shadow); }
.kpi { padding: 20px; display: flex; align-items: center; gap: 16px; }
.kpi strong { display: block; font-size: 1.9rem; line-height: 1.1; font-variant-numeric: tabular-nums; }
.kpi span { color: var(--muted); font-size: 0.9rem; }
.ring { --value: 0; width: 64px; height: 64px; border-radius: 50%; flex: none; background: conic-gradient(var(--passed) calc(var(--value) * 1%), var(--failed-soft) 0); display: grid; place-items: center; }
.ring::after { content: attr(data-label); width: 48px; height: 48px; border-radius: 50%; background: var(--card); display: grid; place-items: center; font-size: 0.75rem; font-weight: 700; }
.kinds { padding: 20px; display: flex; flex-wrap: wrap; gap: 8px; align-items: center; }
.toolbar { position: sticky; top: 0; z-index: 2; display: flex; flex-wrap: wrap; gap: 12px; align-items: center; margin: 24px 0 16px; padding: 12px; background: color-mix(in srgb, var(--surface) 88%, transparent); backdrop-filter: blur(8px); border-radius: 12px; }
.toolbar input[type=search] { flex: 1 1 280px; padding: 10px 14px; border-radius: 10px; border: 1px solid var(--border); background: var(--card); color: var(--text); font: inherit; }
.toolbar label { display: inline-flex; gap: 6px; align-items: center; color: var(--muted); font-size: 0.9rem; }
.contexts { display: grid; grid-template-columns: repeat(auto-fill, minmax(200px, 1fr)); gap: 12px; margin-bottom: 32px; }
.context-card { padding: 14px 16px; text-decoration: none; color: inherit; transition: transform 120ms ease, border-color 120ms ease; }
.context-card:hover { transform: translateY(-2px); border-color: var(--accent); }
.context-card .name { font-weight: 650; }
.context-card .count { color: var(--muted); font-size: 0.85rem; }
.bar { height: 6px; border-radius: 999px; background: var(--failed-soft); overflow: hidden; margin-top: 10px; }
.bar > i { display: block; height: 100%; background: var(--passed); border-radius: 999px; }
section { margin: 40px 0; scroll-margin-top: 80px; }
section > header { display: flex; align-items: baseline; gap: 12px; margin-bottom: 12px; }
section h2 { margin: 0; font-size: 1.35rem; letter-spacing: -0.01em; }
.tally { color: var(--muted); font-size: 0.9rem; }
.tally strong { color: var(--failed); }
details { margin: 8px 0; overflow: hidden; }
summary { cursor: pointer; list-style: none; padding: 12px 16px; font-weight: 600; display: flex; align-items: center; gap: 10px; }
summary::-webkit-details-marker { display: none; }
summary::before { content: "›"; color: var(--muted); transition: transform 120ms ease; display: inline-block; }
details[open] > summary::before { transform: rotate(90deg); }
summary .count { margin-left: auto; color: var(--muted); font-weight: 500; font-size: 0.85rem; }
ul { list-style: none; margin: 0; padding: 0 16px 12px 40px; }
.rule { display: flex; flex-wrap: wrap; align-items: baseline; gap: 8px; padding: 6px 0; border-top: 1px dashed var(--border); }
.mark { flex: none; width: 20px; height: 20px; border-radius: 50%; display: inline-grid; place-items: center; font-size: 0.75rem; font-weight: 800; color: #fff; transform: translateY(3px); }
.passed .mark { background: var(--passed); }
.failed .mark { background: var(--failed); }
.skipped .mark { background: var(--skipped); }
.failed .sentence { color: var(--failed); font-weight: 600; }
.sentence { flex: 1 1 320px; }
.badge { font-size: 0.72rem; padding: 1px 8px; border-radius: 999px; background: var(--accent-soft); color: var(--accent); font-weight: 600; }
.kind-integration { background: #e0f2fe; color: #0369a1; }
.kind-contract { background: #fef3c7; color: #b45309; }
.kind-scenario { background: #fce7f3; color: #be185d; }
.kind-desk { background: #ede9fe; color: #6d28d9; }
.kind-unit { background: var(--passed-soft); color: var(--passed); }
@media (prefers-color-scheme: dark) { .kind-integration { background: #082f49; color: #7dd3fc; } .kind-contract { background: #451a03; color: #fcd34d; } .kind-scenario { background: #500724; color: #f9a8d4; } .kind-desk { background: #2e1065; color: #c4b5fd; } }
.hidden { display: none !important; }
footer { color: var(--muted); font-size: 0.85rem; text-align: center; padding: 24px 16px 48px; }
`;

const script = `
const search = document.getElementById("search");
const onlyBroken = document.getElementById("only-broken");
function filter() {
  const words = search.value.trim().toLowerCase();
  for (const topic of document.querySelectorAll("details")) {
    let shown = 0;
    for (const rule of topic.querySelectorAll(".rule")) {
      const visible = (!words || rule.dataset.text.includes(words) || topic.dataset.topic.includes(words)) && (!onlyBroken.checked || rule.classList.contains("failed"));
      rule.classList.toggle("hidden", !visible);
      shown += visible ? 1 : 0;
    }
    topic.classList.toggle("hidden", shown === 0);
    topic.open = shown > 0 && (words.length > 0 || onlyBroken.checked || topic.dataset.broken === "true");
  }
  for (const section of document.querySelectorAll("section")) {
    section.classList.toggle("hidden", section.querySelectorAll("details:not(.hidden)").length === 0);
  }
}
search.addEventListener("input", filter);
onlyBroken.addEventListener("change", filter);
`;

const mutationOf = (provenance: Provenance, context: string) => {
  const score = provenance.mutationScores?.[context];
  return score === undefined ? "" : ` · mutation ${score} %`;
};

export function renderedPage(contexts: readonly Context[], provenance: Provenance): string {
  const tally = tallyOf(contexts);
  const health = percentOf(tally.passed, tally.rules - tally.skipped);
  const contextCards = contexts
    .map((context) => {
      const contextTally = tallyOf([context]);
      return `<a class="card context-card" href="#${anchorOf(context.name)}"><div class="name">${contextIcons[context.name] ?? "📦"} ${escaped(displayNameOf(context.name))}</div><div class="count">${rulesCount(contextTally.rules)}${brokenNoteOf(contextTally.failed)}${mutationOf(provenance, context.name)}</div><div class="bar"><i style="width:${percentOf(contextTally.passed, contextTally.rules - contextTally.skipped)}%"></i></div></a>`;
    })
    .join("");
  const sections = contexts
    .map((context) => {
      const contextTally = tallyOf([context]);
      const topics = context.topics
        .map((topic) => {
          const broken = topic.rules.some((rule) => rule.outcome === "failed");
          return `<details class="card"${openWhen(broken)} data-topic="${escaped(topic.name.toLowerCase())}" data-broken="${broken}"><summary>${escaped(topic.name)}<span class="count">${topic.rules.length}</span></summary><ul>${topic.rules.map(ruleLine).join("")}</ul></details>`;
        })
        .join("");
      return `<section id="${anchorOf(context.name)}"><header><h2>${contextIcons[context.name] ?? "📦"} ${escaped(displayNameOf(context.name))}</h2><span class="tally">${rulesCount(contextTally.rules)} · ${contextTally.passed} hold${strongBrokenNoteOf(contextTally.failed)}${mutationOf(provenance, context.name)}</span></header>${topics}</section>`;
    })
    .join("");
  const kinds = kindsOf(contexts)
    .map(([kind, count]) => `<span class="badge kind-${kind}">${count} ${kindLabels[kind]}</span>`)
    .join("");
  const commitLink = `https://github.com/${provenance.repository}/commit/${provenance.commit}`;
  const releaseChip = provenance.release ? `<a class="chip" href="https://github.com/${provenance.repository}/releases/tag/${escaped(provenance.release)}">release ${escaped(provenance.release)}</a> ` : "";
  const releaseLinks = (provenance.releases ?? []).map((release) => `<a class="chip" href="${escaped(release)}/">${escaped(release)}</a>`).join(" ");
  const releasesNav = releaseLinks ? `<p class="releases">Rules each release proved: ${releaseLinks}</p>` : "";
  return `<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>Pricing platform rules</title>
<style>${page}</style>
</head>
<body>
<div class="hero"><div class="hero-inner">
<h1>Pricing platform rules</h1>
<p>Every rule below is a test of the platform, read from its name and proved by the CI. Rename a test and its rule follows.</p>
${releaseChip}<a class="chip" href="${commitLink}">commit ${escaped(provenance.commit.slice(0, 8))} · ${escaped(provenance.generatedAt)}</a>
${releasesNav}
</div></div>
<main>
<div class="kpis">
<div class="card kpi"><div class="ring" style="--value:${health}" data-label="${health}%"></div><div><strong>${tally.passed}</strong><span>rules hold</span></div></div>
<div class="card kpi"><div><strong>${tally.rules}</strong><span>${tally.rules === 1 ? "rule" : "rules"} in ${contexts.length} contexts</span></div></div>
<div class="card kpi"><div><strong>${tally.failed}</strong><span>broken</span></div></div>
<div class="card kpi"><div><strong>${tally.skipped}</strong><span>skipped</span></div></div>
<div class="card kinds">${kinds}</div>
</div>
<div class="toolbar"><input id="search" type="search" placeholder="Filter the rules: spread, last look, venue…" aria-label="Filter the rules"><label><input id="only-broken" type="checkbox"> only broken rules</label></div>
<nav class="contexts">${contextCards}</nav>
${sections}
</main>
<footer>Generated from the test reports of the CI by <code>ci/cli/livingDocumentation.ts</code>.</footer>
<script>${script}</script>
</body>
</html>
`;
}
