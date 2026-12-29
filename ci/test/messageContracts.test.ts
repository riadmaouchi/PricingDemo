import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { describe, it } from "node:test";
import { type MessageContracts, type MessageSchema, messageBreaks } from "../src/messageContracts.ts";

const trades = (schema: MessageSchema, transport = {}): MessageContracts => ({ trades: { message: "Trade", delivery: "Durable", format: "Json", schema, ...transport } });
const trade: MessageSchema = {
  type: "object",
  properties: {
    price: { type: "number" },
    side: { enum: ["Buy", "Sell"] },
    legs: { type: "array", items: { type: "object", properties: { ratio: { type: "integer" } } } },
    tiers: { type: "object", additionalProperties: { type: "string" } },
  },
  required: ["price", "side", "legs"],
};
const tradeWith = (properties: Record<string, MessageSchema>, required: string[] = []): MessageSchema => ({ ...trade, properties: { ...trade.properties, ...properties }, required: [...(trade.required ?? []), ...required] });
const breaksOf = (schema: MessageSchema) => messageBreaks(trades(trade), trades(schema));

describe("messages between services", () => {
  it("may gain a topic, and a field that messages already sent can do without", () => {
    assert.deepEqual(messageBreaks({}, trades(trade)), []);
    assert.deepEqual(breaksOf(trade), []);
    assert.deepEqual(breaksOf(tradeWith({ venue: { type: ["string", "null"] }, multiplier: { type: "number" } }, ["venue"])), []);
  });

  it("may not gain a field messages already sent are missing", () => {
    assert.match(breaksOf(tradeWith({ multiplier: { type: "number" } }, ["multiplier"])).join(), /trades Trade\.multiplier is new and required/);
  });

  it("may not lose or change a field the readers in place expect, however deep", () => {
    const { price: _, ...withoutPrice } = trade.properties ?? {};
    assert.match(breaksOf({ ...trade, properties: withoutPrice }).join(), /trades Trade\.price is gone/);
    assert.match(breaksOf(tradeWith({ price: { type: "string" } })).join(), /trades Trade\.price was number, is now string/);
    assert.match(breaksOf(tradeWith({ price: { type: ["number", "null"] } })).join(), /price was number, is now null or number/);
    assert.match(breaksOf(tradeWith({ legs: { type: "array", items: { type: "object", properties: {} } } })).join(), /trades Trade\.legs\[\]\.ratio is gone/);
    assert.match(breaksOf(tradeWith({ tiers: { type: "object", additionalProperties: { type: "integer" } } })).join(), /trades Trade\.tiers\{\} was string, is now integer/);
    assert.match(messageBreaks(trades(tradeWith({ id: { type: "string", format: "uuid" } })), trades(tradeWith({ id: { type: "string", format: "date" } }))).join(), /id was string or uuid, is now date or string/);
  });

  it("may not gain nor lose a value of an enumeration", () => {
    assert.match(breaksOf(tradeWith({ side: { enum: ["Buy", "Sell", "Hold"] } })).join(), /side may now be Hold/);
    assert.match(breaksOf(tradeWith({ side: { enum: ["Buy"] } })).join(), /side may no longer be Sell/);
  });

  it("may not leave their topic, its delivery or its format", () => {
    assert.match(messageBreaks(trades(trade), {}).join(), /trades is gone/);
    assert.deepEqual(messageBreaks(trades(trade), trades(trade, { delivery: "LatestValueOnly", format: "MessagePack" })), ["trades was Durable, is now LatestValueOnly", "trades was Json, is now MessagePack"]);
  });

  it("are read from the document the services publish", () => {
    const published = JSON.parse(readFileSync(new URL("../../api/messages.json", import.meta.url), "utf8")) as MessageContracts;
    const executed = published["quoting.trades-executed"];
    assert.ok(executed);
    const withoutPrice = structuredClone(published);
    delete withoutPrice["quoting.trades-executed"]?.schema.properties?.["price"];

    assert.deepEqual(messageBreaks(published, published), []);
    assert.deepEqual(messageBreaks(published, withoutPrice), ["quoting.trades-executed TradeExecuted.price is gone, the readers in place expect it"]);
  });
});
