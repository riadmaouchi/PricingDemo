import { quoteStream } from "@pricing/desk-kit/quotes/quoteStreams.testkit";
import { blotterKeyActionOf, isTicketKeyAction, neighbourOf, priceKeyEffectOf } from "./blotterKeys";

const none = { ctrlKey: false, metaKey: false, altKey: false };
const shown = [quoteStream({ RequestId: "a" }), quoteStream({ RequestId: "b" }), quoteStream({ RequestId: "c" })];

describe("blotter keys", () => {
  it("moves with J and K or the arrows, and pulls or resumes with X", () => {
    expect(["j", "ArrowDown", "k", "ArrowUp", "x"].map((key) => blotterKeyActionOf(key, none, false))).toEqual([
      "next",
      "next",
      "previous",
      "previous",
      "pullOrResume",
    ]);
    expect(blotterKeyActionOf("q", none, false)).toBeNull();
  });

  it("never acts while the trader types or holds a modifier", () => {
    expect(blotterKeyActionOf("j", none, true)).toBeNull();
    expect(blotterKeyActionOf("j", { ...none, metaKey: true }, false)).toBeNull();
    expect(blotterKeyActionOf("x", { ...none, ctrlKey: true }, false)).toBeNull();
    expect(blotterKeyActionOf("k", { ...none, altKey: true }, false)).toBeNull();
  });

  it("moves to the neighbour in the order shown, staying at the ends", () => {
    expect(neighbourOf(shown, "b", 1)).toBe("c");
    expect(neighbourOf(shown, "c", 1)).toBe("c");
    expect(neighbourOf(shown, "a", -1)).toBe("a");
    expect(neighbourOf(shown, "gone", 1)).toBe("a");
    expect(neighbourOf([], "a", 1)).toBeNull();
  });

  it("moves the price by a tick with the side arrows, and goes to the manual price or the rejection with P and R", () => {
    expect(["ArrowLeft", "ArrowRight", "p", "r"].map((key) => blotterKeyActionOf(key, none, false))).toEqual([
      "skewDown",
      "skewUp",
      "price",
      "reject",
    ]);
    const streaming = quoteStream({ Status: "Streaming", Mode: "Automatic", HalfSpreadInTicks: 2, SkewInTicks: 0 });

    expect(priceKeyEffectOf("skewUp", streaming)).toEqual({ kind: "adjust", halfSpreadInTicks: 2, skewInTicks: 1 });
    expect(priceKeyEffectOf("skewDown", streaming)).toEqual({ kind: "adjust", halfSpreadInTicks: 2, skewInTicks: -1 });
    expect(priceKeyEffectOf("price", streaming)).toEqual({ kind: "focus", field: "price" });
    expect(priceKeyEffectOf("reject", quoteStream({ Status: "Pulled" }))).toEqual({ kind: "focus", field: "reject" });
  });

  it("changes the volatility with plus and minus, applies it with Enter and goes to the hedge with H", () => {
    expect(["+", "=", "-", "Enter", "h"].map((key) => blotterKeyActionOf(key, none, false))).toEqual([
      "volatilityUp",
      "volatilityUp",
      "volatilityDown",
      "applyVolatility",
      "hedge",
    ]);
    expect(isTicketKeyAction("applyVolatility")).toBe(true);
    expect(isTicketKeyAction("hedge")).toBe(false);
    expect(priceKeyEffectOf("volatilityUp", quoteStream({ Status: "Streaming" }))).toBeNull();
  });

  it("leaves a settled request, a manual price and a skew at its bound alone", () => {
    expect(priceKeyEffectOf("skewUp", quoteStream({ Status: "Expired", Mode: "Automatic" }))).toBeNull();
    expect(priceKeyEffectOf("skewUp", quoteStream({ Status: "Streaming", Mode: "Manual" }))).toBeNull();
    expect(
      priceKeyEffectOf("skewUp", quoteStream({ Status: "Streaming", Mode: "Automatic", SkewInTicks: 50 })),
    ).toBeNull();
    expect(priceKeyEffectOf("price", null)).toBeNull();
    expect(priceKeyEffectOf("next", quoteStream({ Status: "Streaming" }))).toBeNull();
  });
});
