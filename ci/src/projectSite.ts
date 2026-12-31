import { posix } from "node:path";

export type SiteSection = "guides" | "decisions";

export interface PublishedDocument {
  source: string;
  route: string;
  section: SiteSection;
  order: number;
}

export interface SiteLocation {
  base: string;
  repository: string;
  commit: string;
}

export const publishedGuides: readonly string[] = [
  "architecture",
  "domain",
  "running",
  "configuration",
  "azure-setup",
  "operations",
  "alerts",
  "dashboards",
  "security",
  "quality",
  "benchmarks",
  "capacity",
  "desk",
  "commands",
  "pitfalls",
];

const decisionFile = /^docs\/decisions\/(\d{4})-[a-z0-9-]+\.md$/;

export function publishedDocumentsOf(files: readonly string[]): PublishedDocument[] {
  return files.flatMap((file): PublishedDocument[] => {
    const decision = decisionFile.exec(file);
    if (decision) {
      return [{ source: file, route: `decisions/${posix.basename(file, ".md")}`, section: "decisions", order: Number(decision[1]) }];
    }
    if (file === "docs/decisions/README.md") {
      return [{ source: file, route: "decisions", section: "decisions", order: 0 }];
    }
    const guide = publishedGuides.indexOf(posix.basename(file, ".md"));
    if (guide >= 0 && posix.dirname(file) === "docs" && file.endsWith(".md")) {
      return [{ source: file, route: `guides/${posix.basename(file, ".md")}`, section: "guides", order: guide + 1 }];
    }
    return [];
  });
}

export function titleAndBodyOf(markdown: string): { title: string; body: string } {
  const lines = markdown.replaceAll("\r\n", "\n").split("\n");
  const headingIndex = lines.findIndex((line) => line.startsWith("# "));
  if (headingIndex < 0) {
    return { title: "", body: markdown };
  }
  const title = (lines[headingIndex] ?? "").slice(2).trim();
  const body = [...lines.slice(0, headingIndex), ...lines.slice(headingIndex + 1)].join("\n").replace(/^\n+/, "");
  return { title, body };
}

export const picturesDirectory = "docs/images";

const isExternal = (target: string) => /^[a-z][a-z0-9+.-]*:/i.test(target) || target.startsWith("//");

export function linkTargetOf(target: string, document: PublishedDocument, documents: readonly PublishedDocument[], location: SiteLocation): string {
  if (isExternal(target) || target.startsWith("#") || target === "") {
    return target;
  }
  const [path = "", anchor] = target.split("#", 2);
  const fragment = anchor === undefined ? "" : `#${anchor}`;
  const resolved = posix.normalize(posix.join(posix.dirname(document.source), path));
  const published = documents.find((candidate) => candidate.source === resolved);
  if (published) {
    return `${location.base}${published.route}/${fragment}`;
  }
  if (resolved.startsWith("..")) {
    return target;
  }
  if (resolved.startsWith(`${picturesDirectory}/`)) {
    return `${location.base}${posix.relative("docs", resolved)}`;
  }
  return `https://github.com/${location.repository}/blob/${location.commit}/${resolved}${fragment}`;
}

const markdownLink = /(!?\[[^\]]*\])\(([^)\s]+)(\s+"[^"]*")?\)/g;

export function linksRewritten(body: string, document: PublishedDocument, documents: readonly PublishedDocument[], location: SiteLocation): string {
  let inFence = false;
  return body
    .split("\n")
    .map((line) => {
      if (line.trimStart().startsWith("```")) {
        inFence = !inFence;
        return line;
      }
      return inFence ? line : line.replaceAll(markdownLink, (_, label: string, target: string, title = "") => `${label}(${linkTargetOf(target, document, documents, location)}${title})`);
    })
    .join("\n");
}

const yamlString = (text: string) => JSON.stringify(text);

export function sitePageOf(markdown: string, document: PublishedDocument, documents: readonly PublishedDocument[], location: SiteLocation): string {
  const { title, body } = titleAndBodyOf(markdown);
  const pageTitle = title === "" ? posix.basename(document.route) : title;
  const editUrl = `https://github.com/${location.repository}/blob/main/${document.source}`;
  const frontmatter = ["---", `title: ${yamlString(pageTitle)}`, "sidebar:", `  order: ${document.order}`, `editUrl: ${yamlString(editUrl)}`, "---", ""].join("\n");
  return `${frontmatter}\n${linksRewritten(body, document, documents, location)}`;
}

export interface DecisionSummary {
  number: string;
  title: string;
  route: string;
}

export function decisionsOf(documents: readonly PublishedDocument[], titleOf: (source: string) => string): DecisionSummary[] {
  return documents
    .filter((document) => document.section === "decisions" && document.order > 0)
    .sort((left, right) => left.order - right.order)
    .map((document) => {
      const title = titleOf(document.source);
      const [number = "", ...rest] = title.split(" — ");
      return { number, title: rest.join(" — ") || title, route: document.route };
    });
}

export function decisionsIndexPageOf(readme: string, decisions: readonly DecisionSummary[], location: SiteLocation): string {
  const { title, body } = titleAndBodyOf(readme);
  const introduction = body.split("\n").filter((line) => !line.startsWith("|")).join("\n").trim();
  const rows = decisions.map((decision) => `| [${decision.number}](${location.base}${decision.route}/) | ${decision.title.replaceAll("|", "\\|")} |`);
  const editUrl = `https://github.com/${location.repository}/blob/main/docs/decisions/README.md`;
  return [
    "---",
    `title: ${yamlString(title === "" ? "Architecture decisions" : title)}`,
    "sidebar:",
    "  order: 0",
    "  label: All decisions",
    `editUrl: ${yamlString(editUrl)}`,
    "---",
    "",
    introduction,
    "",
    "| No. | Decision |",
    "|---|---|",
    ...rows,
    "",
  ].join("\n");
}

export interface SiteFigures {
  rules: number;
  brokenRules: number;
  contexts: number;
  mutationScore: number | null;
  decisions: number;
  pitfalls: number;
  benchmarks: number;
  checkGroups: number;
}

export function pitfallsIn(markdown: string): number {
  return markdown.split("\n").filter((line) => line.startsWith("- ")).length;
}
