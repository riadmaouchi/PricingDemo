import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { decisionsIndexPageOf, decisionsOf, linksRewritten, linkTargetOf, pitfallsIn, publishedDocumentsOf, sitePageOf, titleAndBodyOf } from "../src/projectSite.ts";

const location = { base: "/PricingDemo/", repository: "owner/PricingDemo", commit: "abc123" };
const documents = publishedDocumentsOf([
  "docs/architecture.md",
  "docs/pitfalls.md",
  "docs/ui-overhaul-plan-2026-12-19.md",
  "docs/decisions/README.md",
  "docs/decisions/0001-keep-argo-cd.md",
  "docs/decisions/0047-the-component-kit-lives-in-storybook.md",
  "README.md",
]);
const architecture = documents.find((document) => document.source === "docs/architecture.md");
const firstDecision = documents.find((document) => document.source === "docs/decisions/0001-keep-argo-cd.md");

describe("project site", () => {
  it("publishes the guides and the decisions, never the dated plans nor files outside the docs", () => {
    assert.deepEqual(
      documents.map((document) => [document.source, document.route, document.section, document.order]),
      [
        ["docs/architecture.md", "guides/architecture", "guides", 1],
        ["docs/pitfalls.md", "guides/pitfalls", "guides", 15],
        ["docs/decisions/README.md", "decisions", "decisions", 0],
        ["docs/decisions/0001-keep-argo-cd.md", "decisions/0001-keep-argo-cd", "decisions", 1],
        ["docs/decisions/0047-the-component-kit-lives-in-storybook.md", "decisions/0047-the-component-kit-lives-in-storybook", "decisions", 47],
      ],
    );
  });

  it("takes the title from the first heading and leaves the rest of the page as it was", () => {
    assert.deepEqual(titleAndBodyOf("# 0001 — Keep Argo CD\n\n**Context.** Slow.\n# Not a title"), {
      title: "0001 — Keep Argo CD",
      body: "**Context.** Slow.\n# Not a title",
    });
    assert.deepEqual(titleAndBodyOf("No heading here"), { title: "", body: "No heading here" });
  });

  it("sends a link to a published page to the site, and a link to a file of the repository to GitHub at the commit", () => {
    assert.ok(architecture && firstDecision);
    assert.equal(linkTargetOf("decisions/0001-keep-argo-cd.md", architecture, documents, location), "/PricingDemo/decisions/0001-keep-argo-cd/");
    assert.equal(linkTargetOf("pitfalls.md#workstation", architecture, documents, location), "/PricingDemo/guides/pitfalls/#workstation");
    assert.equal(linkTargetOf("../architecture.md", firstDecision, documents, location), "/PricingDemo/guides/architecture/");
    assert.equal(linkTargetOf("README.md", firstDecision, documents, location), "/PricingDemo/decisions/");
    assert.equal(
      linkTargetOf("../../eng/renderDeploymentCommand.ts", firstDecision, documents, location),
      "https://github.com/owner/PricingDemo/blob/abc123/eng/renderDeploymentCommand.ts",
    );
    assert.equal(
      linkTargetOf("ui-overhaul-plan-2026-12-19.md", architecture, documents, location),
      "https://github.com/owner/PricingDemo/blob/abc123/docs/ui-overhaul-plan-2026-12-19.md",
    );
  });

  it("shows a picture of the docs from the site itself", () => {
    assert.ok(architecture && firstDecision);
    assert.equal(linkTargetOf("images/dashboards/pricing-engine.png", architecture, documents, location), "/PricingDemo/images/dashboards/pricing-engine.png");
    assert.equal(linkTargetOf("../images/dashboards/pricing-engine.png", firstDecision, documents, location), "/PricingDemo/images/dashboards/pricing-engine.png");
  });

  it("leaves external links, anchors and links outside the repository alone", () => {
    assert.ok(architecture);
    for (const target of ["https://www.deribit.com/", "mailto:desk@example.com", "#context", "../../outside.md"]) {
      assert.equal(linkTargetOf(target, architecture, documents, location), target);
    }
  });

  it("rewrites links in the text and images, keeps their titles, and never touches code blocks", () => {
    assert.ok(architecture);
    const body = [
      "See [the pitfalls](pitfalls.md \"every failure\") and ![chart](../web/chart.png).",
      "```md",
      "[kept](pitfalls.md)",
      "```",
    ].join("\n");
    assert.equal(
      linksRewritten(body, architecture, documents, location),
      [
        'See [the pitfalls](/PricingDemo/guides/pitfalls/ "every failure") and ![chart](https://github.com/owner/PricingDemo/blob/abc123/web/chart.png).',
        "```md",
        "[kept](pitfalls.md)",
        "```",
      ].join("\n"),
    );
  });

  it("writes a page with its title, its place in the sidebar and where to edit it", () => {
    assert.ok(firstDecision);
    const page = sitePageOf('# 0001 — Keep "Argo CD"\n\nSee [the index](README.md).', firstDecision, documents, location);
    assert.equal(
      page,
      [
        "---",
        'title: "0001 — Keep \\"Argo CD\\""',
        "sidebar:",
        "  order: 1",
        'editUrl: "https://github.com/owner/PricingDemo/blob/main/docs/decisions/0001-keep-argo-cd.md"',
        "---",
        "",
        "See [the index](/PricingDemo/decisions/).",
      ].join("\n"),
    );
  });

  it("lists the decisions in their order with their number and their title", () => {
    const titles: Record<string, string> = {
      "docs/decisions/0001-keep-argo-cd.md": "0001 — Keep Argo CD",
      "docs/decisions/0047-the-component-kit-lives-in-storybook.md": "0047 — The component kit lives in Storybook",
    };
    assert.deepEqual(
      decisionsOf(documents, (source) => titles[source] ?? ""),
      [
        { number: "0001", title: "Keep Argo CD", route: "decisions/0001-keep-argo-cd" },
        { number: "0047", title: "The component kit lives in Storybook", route: "decisions/0047-the-component-kit-lives-in-storybook" },
      ],
    );
  });

  it("indexes every decision from the decisions themselves, whatever the hand-written table still lists", () => {
    const readme = "# Architecture decisions\n\nOne decision per file.\n\n| No. | Decision | Status |\n|---|---|---|\n| [0001](0001-keep-argo-cd.md) | Keep Argo CD | Accepted |\n";
    const page = decisionsIndexPageOf(
      readme,
      [
        { number: "0001", title: "Keep Argo CD", route: "decisions/0001-keep-argo-cd" },
        { number: "0047", title: "Kit | Storybook", route: "decisions/0047-kit" },
      ],
      location,
    );
    assert.equal(
      page,
      [
        "---",
        'title: "Architecture decisions"',
        "sidebar:",
        "  order: 0",
        "  label: All decisions",
        'editUrl: "https://github.com/owner/PricingDemo/blob/main/docs/decisions/README.md"',
        "---",
        "",
        "One decision per file.",
        "",
        "| No. | Decision |",
        "|---|---|",
        "| [0001](/PricingDemo/decisions/0001-keep-argo-cd/) | Keep Argo CD |",
        "| [0047](/PricingDemo/decisions/0047-kit/) | Kit \\| Storybook |",
        "",
      ].join("\n"),
    );
  });

  it("counts the pitfalls as the items of their list", () => {
    assert.equal(pitfallsIn("# Pitfalls\n\nIntro.\n\n## Services\n\n- one\n- two\n  still two\n\n## Prices\n\n- three"), 3);
  });
});
