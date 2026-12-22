import assert from "node:assert/strict";
import { describe, it } from "node:test";
import {
  contextOf,
  displayNameOf,
  kindOf,
  livingDocumentation,
  releasesNewestFirst,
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

  it("lists the pages of earlier releases, newest first, and nothing that is not a release", () => {
    assert.deepEqual(releasesNewestFirst(["badges", "v0.2.0", "v0.10.1", "v0.9.3", "index.html", "v1.0.0-rc.1", "v0.10.0"]), ["v0.10.1", "v0.10.0", "v0.9.3", "v0.2.0"]);
  });
});
