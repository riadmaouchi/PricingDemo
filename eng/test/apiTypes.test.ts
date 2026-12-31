import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { describe, it } from "node:test";
import { documentsReadByTheDesk, typesFileOf, typesOf } from "../apiTypes.ts";

const documentOf = (schemas: object) => JSON.stringify({ openapi: "3.1.2", info: { title: "test", version: "v1" }, paths: {}, components: { schemas } });

describe("types of the answers the desk reads", () => {
  for (const document of documentsReadByTheDesk) {
    it(`are up to date with ${document}, otherwise run: mise run desk:api-types`, async () => {
      assert.equal(readFileSync(typesFileOf(document), "utf8"), await typesOf(readFileSync(`api/${document}.json`, "utf8")));
    });
  }

  it("read a number the API also accepts as text as a number, null included", async () => {
    const types = await typesOf(
      documentOf({
        Position: {
          type: "object",
          required: ["quantity", "price", "trades"],
          properties: { quantity: { type: ["number", "string"] }, price: { type: ["null", "number", "string"] }, trades: { type: ["integer", "string"] } },
        },
      }),
    );

    assert.match(types, /quantity: number;/);
    assert.match(types, /price: number \| null;/);
    assert.match(types, /trades: number;/);
  });

  it("keep the words an answer may hold, and names each answer", async () => {
    const types = await typesOf(documentOf({ Settled: { type: "object", required: ["outcome"], properties: { outcome: { type: "string", enum: ["Traded", "Expired"] } } } }));

    assert.match(types, /outcome: "Traded" \| "Expired";/);
    assert.match(types, /export type Settled = components\['schemas'\]\['Settled'\];/);
  });

  it("are written in a file named after the document", () => {
    assert.equal(typesFileOf("request-history-api"), "web/packages/desk-kit/src/wire/requestHistoryApi.generated.ts");
  });
});
