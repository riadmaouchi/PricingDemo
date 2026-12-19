import { blotterKeyActionOf, neighbourOf } from "./blotterKeys";
import { quoteStream } from "./quoteStreams.testkit";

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
});
