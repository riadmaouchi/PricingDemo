import assert from "node:assert/strict";
import { describe, it } from "node:test";
import {
  contextOf,
  displayNameOf,
  kindOf,
  livingDocumentation,
  releasesNewestFirst,
  renderedPage,
  resultsOfJUnit,
  resultsOfTrx,
  sentenceOf,
  tallyOf,
  topicOf,
} from "../src/livingDocumentation.ts";

const trx = `<TestRun><Results>
  <UnitTestResult testName="Quoting.Entities.Tests.QuoteStreamTests.A_client_hitting_a_replaced_version_at_the_same_price_is_served" outcome="Passed" />
  <UnitTestResult testName="Quoting.Entities.Tests.AutomaticPricingTests.Automatic_pricing_needs_a_spread_and_a_bounded_skew(halfSpread: 0, skew: 1)" outcome="Passed" />
  <UnitTestResult testName="Quoting.Entities.Tests.AutomaticPricingTests.Automatic_pricing_needs_a_spread_and_a_bounded_skew(halfSpread: 1, skew: 9)" outcome="Failed" />
  <UnitTestResult testName="Quoting.Entities.Tests.AutomaticPricingTests.A_skew_shifts_both_sides_by_whole_ticks" outcome="NotExecuted" />
  <UnitTestResult testName="NoNamespace" outcome="Passed" />
</Results></TestRun>`;

const junit = `<testsuites>
  <testsuite name="src/quotes/QuoteTicket.test.tsx">
    <testcase classname="src/quotes/QuoteTicket.test.tsx" name="quote ticket &gt; hits the ask &amp; shows the trade" time="0.1"></testcase>
    <testcase classname="src/quotes/QuoteTicket.test.tsx" name="quote ticket &gt; refuses an expired quote" time="0.1"><failure message="expected"/></testcase>
    <testcase classname="src/chains/spotIndex.test.ts" name="keeps the newest spot" time="0.1"/>
    <testcase classname="src/chains/spotIndex.test.ts" name="ignores a stale venue" time="0.1"><skipped/></testcase>
  </testsuite>
</testsuites>`;

describe("living documentation", () => {
  it("names contexts, kinds, topics and sentences the way the tests are named", () => {
    assert.equal(contextOf("PricingParameters.UseCases.Tests"), "PricingParameters");
    assert.equal(kindOf("Positions.Api.IntegrationTests"), "integration");
    assert.equal(kindOf("Messaging.ContractTests"), "contract");
    assert.equal(kindOf("MarketData.Scenarios.Tests"), "scenario");
    assert.equal(kindOf("Quoting.Entities.Tests"), "unit");
    assert.equal(topicOf("Gateway.Tests.DeskExperience.WebVitalsTests"), "Web vitals");
    assert.equal(topicOf("Gateway.Tests.MCPToolsTest"), "MCP tools");
    assert.equal(topicOf("Pricing.Tests.UnderlyingGrainTests"), "Underlying grain");
    assert.equal(sentenceOf("a_client_sees__its_prices_"), "A client sees its prices");
    assert.equal(sentenceOf(""), "");
    assert.equal(displayNameOf("PricingParameters"), "Pricing parameters");
    assert.equal(displayNameOf("MarketData"), "Market data");
  });

  it("reads each result of a TRX report, without the arguments of a theory", () => {
    const results = resultsOfTrx("Quoting.Entities.Tests", trx);

    assert.equal(results.length, 4);
    assert.deepEqual(results[1], {
      context: "Quoting",
      kind: "unit",
      topic: "Automatic pricing",
      test: "Automatic_pricing_needs_a_spread_and_a_bounded_skew",
      outcome: "passed",
    });
    assert.deepEqual(
      results.map((result) => result.outcome),
      ["passed", "passed", "failed", "skipped"],
    );
  });

  it("reads each test case of a JUnit report, grouped by its describe or else by its file", () => {
    const results = resultsOfJUnit("Desk", junit);

    assert.deepEqual(
      results.map((result) => [result.topic, result.test, result.outcome]),
      [
        ["Quote ticket", "Hits the ask & shows the trade", "passed"],
        ["Quote ticket", "Refuses an expired quote", "failed"],
        ["Spot index", "Keeps the newest spot", "passed"],
        ["Spot index", "Ignores a stale venue", "skipped"],
      ],
    );
    assert.ok(results.every((result) => result.kind === "desk" && result.context === "Desk"));
  });

  it("makes one rule of every example of a theory, broken when any example fails", () => {
    const contexts = livingDocumentation([...resultsOfTrx("Quoting.Entities.Tests", trx), ...resultsOfJUnit("Desk", junit)]);

    assert.deepEqual(
      contexts.map((context) => context.name),
      ["Desk", "Quoting"],
    );
    const automaticPricing = contexts[1].topics.find((topic) => topic.name === "Automatic pricing");
    assert.deepEqual(automaticPricing?.rules, [
      { sentence: "A skew shifts both sides by whole ticks", outcome: "skipped", examples: 1, kind: "unit" },
      { sentence: "Automatic pricing needs a spread and a bounded skew", outcome: "failed", examples: 2, kind: "unit" },
    ]);
    assert.deepEqual(tallyOf(contexts), { rules: 7, passed: 3, failed: 2, skipped: 2 });
  });

  it("publishes a page naming its commit, opening topics with a broken rule and escaping test names", () => {
    const contexts = livingDocumentation([
      ...resultsOfJUnit("Desk", junit),
      { context: "Positions", kind: "integration", topic: "Booking", test: "Books_<every>_leg", outcome: "passed" },
    ]);

    const page = renderedPage(contexts, { commit: "0123456789abcdef", generatedAt: "2026-12-17 16:00 UTC", repository: "owner/repo" });

    assert.match(page, /<title>Pricing platform rules<\/title>/);
    assert.match(page, /href="https:\/\/github\.com\/owner\/repo\/commit\/0123456789abcdef">commit 01234567 · 2026-12-17 16:00 UTC<\/a>/);
    assert.match(page, /<details class="card" open data-topic="quote ticket" data-broken="true"><summary>Quote ticket<span class="count">2<\/span>/);
    assert.match(page, /<details class="card" data-topic="spot index" data-broken="false">/);
    assert.match(page, /<span class="sentence">Books &lt;every&gt; leg<\/span><span class="badge kind-integration">integration<\/span>/);
    assert.match(page, /<span class="sentence">Hits the ask &amp; shows the trade<\/span><\/li>/);
    assert.match(page, /<strong>1 broken<\/strong>/);
    assert.match(page, /class="ring" style="--value:75" data-label="75%"/);
    assert.match(page, /<a class="card context-card" href="#positions"><div class="name">📒 Positions<\/div><div class="count">1 rule<\/div><div class="bar"><i style="width:100%"><\/i>/);
    assert.match(page, /<span class="badge kind-desk">4 desk<\/span><span class="badge kind-integration">1 integration<\/span>/);
  });

  it("shows the mutation score of each context and the release a page belongs to", () => {
    const contexts = livingDocumentation([...resultsOfTrx("Quoting.Entities.Tests", trx), ...resultsOfJUnit("Desk", junit)]);
    const page = renderedPage(contexts, { commit: "0123456789abcdef", generatedAt: "2026-12-19 18:00 UTC", repository: "owner/repo", release: "v0.6.0", mutationScores: { Quoting: 87.5 } });

    assert.match(page, /mutation 87.5 %/);
    assert.equal(page.match(/mutation \d/g)?.length, 2);
    assert.match(page, /href="https:\/\/github.com\/owner\/repo\/releases\/tag\/v0.6.0">release v0.6.0</);
    assert.doesNotMatch(page, /Rules each release proved/);
  });

  it("lists the pages of earlier releases, newest first, and nothing that is not a release", () => {
    assert.deepEqual(releasesNewestFirst(["badges", "v0.2.0", "v0.10.1", "v0.9.3", "index.html", "v1.0.0-rc.1", "v0.10.0"]), ["v0.10.1", "v0.10.0", "v0.9.3", "v0.2.0"]);
    const page = renderedPage([], { commit: "0123456789abcdef", generatedAt: "2026-12-19 18:00 UTC", repository: "owner/repo", releases: ["v0.6.0", "v0.5.0"] });

    assert.match(page, /Rules each release proved: <a class="chip" href="v0.6.0\/">v0.6.0<\/a> <a class="chip" href="v0.5.0\/">v0.5.0<\/a>/);
  });
});
