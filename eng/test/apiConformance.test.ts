import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { describe, it } from "node:test";
import { apisReachedByATrader, conformanceArguments, depthOf, documentAsServedByTheGateway } from "../apiConformance.ts";

const deskUrl = "https://desk.test";
const documentOf = (name: string) => JSON.parse(readFileSync(`api/${name}.json`, "utf8"));
const positions = apisReachedByATrader.find(({ document }) => document === "positions-api") ?? assert.fail();

describe("answers of the APIs against their documents", () => {
  it("reads each document at the address the gateway really serves it under", () => {
    const { ReverseProxy } = JSON.parse(readFileSync("src/Gateway/Gateway/appsettings.json", "utf8")) as {
      ReverseProxy: { Routes: Record<string, { Match: { Path: string }; Transforms: { PathPattern?: string }[] }> };
    };
    const served = Object.values(ReverseProxy.Routes).map(({ Match, Transforms }) => `${Match.Path} ${Transforms[0]?.PathPattern}`);

    for (const { servedUnder, documentedUnder } of apisReachedByATrader) {
      assert.ok(served.includes(`${servedUnder}/{**remainder} ${documentedUnder}/{**remainder}`), servedUnder);
    }
  });

  for (const api of apisReachedByATrader) {
    it(`finds something to ask ${api.document}`, () => {
      const served = documentAsServedByTheGateway(documentOf(api.document), api, deskUrl);

      assert.deepEqual(served.servers, [{ url: `${deskUrl}${api.servedUnder}` }]);
      assert.ok(Object.keys(served.paths).length > 0);
      assert.ok(Object.keys(served.paths).every((path) => path.startsWith("/") && !path.startsWith("/v1")));
    });
  }

  it("leaves out what only a client may read, and refuses a path the gateway does not serve", () => {
    const document = { paths: { "/v1/positions": "all", "/v1/positions/result": "result", "/v1/positions/mine": "mine" } };

    assert.deepEqual(documentAsServedByTheGateway(document, positions, deskUrl).paths, { "/": "all", "/result": "result" });
    assert.throws(() => documentAsServedByTheGateway({ paths: { "/v2/elsewhere": "" } }, positions, deskUrl), /does not serve/);
  });

  it("asks the same questions again on a pull request, and more and new ones at night", () => {
    const onAChange = conformanceArguments("positions.json", positions, deskUrl, "session=abc", depthOf({}));
    const atNight = conformanceArguments("positions.json", positions, deskUrl, "session=abc", depthOf({ API_CONFORMANCE_DEPTH: "night" }));

    assert.ok(onAChange.includes("--generation-deterministic"));
    assert.ok(!atNight.includes("--generation-deterministic"));
    assert.equal(onAChange[onAChange.indexOf("--max-examples") + 1], "15");
    assert.equal(atNight[atNight.indexOf("--max-examples") + 1], "60");
    assert.ok(onAChange.includes("Cookie: session=abc") && onAChange.includes("X-CSRF: 1"));
  });
});
