import { decode, encode } from "@msgpack/msgpack";
import { describe, expect, it } from "vitest";
import { describedValue, framed, messagesOf, type PackedValue, pack, textOf, unpack, utf8Of } from "./messagePack.ts";

const traderBoardSnapshot = {
  Kind: "Snapshot",
  Sequence: 70_000,
  BaseSequence: 0,
  UnderlyingSymbol: "BTC",
  ExpiryDate: "2026-12-25",
  ValuedAtUnixMilliseconds: 1_795_972_007_920,
  SpotPrice: 91_234.56,
  IsSpotStale: false,
  Composition: { OptionIds: ["7d0f6c8e-0000-4000-8000-000000000001"], IsCall: [true], Strikes: [62_000] },
  MeasureNames: ["TheoreticalValue", "Delta"],
  ChangedOptionIndices: [0, 1, 2, 300, 70_000],
  Measures: [
    [1_234.5, -0.25],
    [0.5, 1e-9],
  ],
  VenueNames: null,
};

const values: PackedValue[] = [
  null,
  true,
  false,
  0,
  127,
  128,
  255,
  65_535,
  65_536,
  4_294_967_295,
  -1,
  -32,
  -33,
  -2_147_483_648,
  -2_147_483_649,
  1.5,
  "",
  "Chaîne d'options 📈",
  "x".repeat(31),
  "x".repeat(255),
  "x".repeat(70_000),
  Array.from({ length: 20 }, (_, index) => index),
  Object.fromEntries(Array.from({ length: 20 }, (_, index) => [`k${index}`, index])),
  traderBoardSnapshot,
];

describe("the MessagePack codec of the load test", () => {
  it.each(values.map((value) => [value]))("writes %j as the desk encoder reads it", (value) => {
    expect(decode(pack(value))).toEqual(value);
  });

  it.each(values.map((value) => [value]))("reads %j as the desk encoder writes it", (value) => {
    expect(unpack(encode(value))).toEqual(value);
  });

  it("reads single precision floats, 64-bit integers and binary data", () => {
    expect(unpack(encode(new Float32Array([0.5])[0], { forceFloat32: true }))).toBe(0.5);
    expect(unpack(encode(2 ** 40))).toBe(2 ** 40);
    expect(unpack(encode(-(2 ** 40)))).toBe(-(2 ** 40));
    expect(unpack(encode(new Uint8Array([1, 2, 3])))).toEqual(new Uint8Array([1, 2, 3]));
  });

  it("skips the values of the keys a simulated trader does not read, at any depth, and reads every other one", () => {
    const withoutBoards = values.filter((value) => value !== traderBoardSnapshot);
    const envelope = [2, {}, "1", traderBoardSnapshot, { after: withoutBoards }];
    const { Measures: _measures, ChangedOptionIndices: _indices, ...kept } = traderBoardSnapshot;

    expect(unpack(encode(envelope), new Set(["Measures", "ChangedOptionIndices"]))).toEqual([
      2,
      {},
      "1",
      kept,
      { after: withoutBoards },
    ]);
  });

  it.each(values.map((value) => [value]))("skips %j and reads the value after it", (value) => {
    expect(unpack(encode({ skipped: value, kept: "next" }), new Set(["skipped"]))).toEqual({ kept: "next" });
  });

  it("skips binary data, extensions, single precision floats and 64-bit integers", () => {
    const skipped = [new Uint8Array(300), new Date(0), new Float32Array([0.5])[0] ?? 0, 2 ** 40, -(2 ** 40)];

    expect(unpack(encode({ skipped, kept: 1 }, { forceFloat32: true }), new Set(["skipped"]))).toEqual({ kept: 1 });
  });

  it("encodes text in UTF-8 both ways", () => {
    const text = "Référentiel € 𝛔";

    expect([...utf8Of(text)]).toEqual([...new TextEncoder().encode(text)]);
    expect(textOf(new TextEncoder().encode(text))).toBe(text);
  });

  it("splits a WebSocket frame into the length-prefixed hub messages it carries", () => {
    const small = pack([6]);
    const large = pack("x".repeat(300));

    const frame = new Uint8Array([...framed(small), ...framed(large)]);

    expect(messagesOf(frame).map((message) => unpack(message))).toEqual([[6], "x".repeat(300)]);
    expect(framed(large).slice(0, 2)).toEqual(new Uint8Array([0xaf, 0x02]));
  });
});

describe("described hub value", () => {
  it("writes a text as it is and any other value readably, never as [object Object]", () => {
    expect(describedValue("BTC")).toBe("BTC");
    expect(describedValue(42)).toBe("42");
    expect(describedValue(false)).toBe("false");
    expect(describedValue(new Error("refused"))).toBe("refused");
    expect(describedValue({ Kind: "Snapshot" })).toBe('{"Kind":"Snapshot"}');
    expect(describedValue(undefined)).toBe("undefined");
  });
});
