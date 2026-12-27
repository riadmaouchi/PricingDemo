import { describe, expect, it } from "vitest";
import { type ConversationChange, conversationAfter, type Exchange } from "./assistantConversation";

const after = (...changes: ConversationChange[]) =>
  changes.reduce<readonly Exchange[]>((exchanges, change) => conversationAfter(exchanges, change), []);

describe("assistant conversation", () => {
  it("adds up the text and tells each reading once, in the order they were made", () => {
    expect(
      after(
        { kind: "asked", question: "why?" },
        { kind: "reading", reading: "describe_spot" },
        { kind: "text", text: "The spot " },
        { kind: "reading", reading: "describe_desk" },
        { kind: "reading", reading: "describe_spot" },
        { kind: "text", text: "fell." },
        { kind: "ended", ending: "Answered", tokensSpentToday: 10 },
      ),
    ).toEqual([
      {
        id: 0,
        question: "why?",
        readings: ["describe_spot", "describe_desk"],
        answer: "The spot fell.",
        ending: "Answered",
      },
    ]);
  });

  it("opens an exchange of its own for what the desk told", () => {
    const [asked, told] = after(
      { kind: "asked", question: "why?" },
      { kind: "ended", ending: "Answered", tokensSpentToday: 10 },
      { kind: "seen", events: ["VenueWentSilent"] },
      { kind: "text", text: "Deribit is silent." },
    );

    expect(asked).not.toHaveProperty("events");
    expect(told).toEqual({
      id: 1,
      question: "",
      events: ["VenueWentSilent"],
      readings: [],
      answer: "Deribit is silent.",
      ending: null,
    });
  });

  it("changes only the exchange under way", () => {
    const [first, second] = after(
      { kind: "asked", question: "one" },
      { kind: "ended", ending: "TooSlow", tokensSpentToday: 0 },
      { kind: "interrupted", ending: "Unreachable" },
      { kind: "text", text: "late" },
      { kind: "asked", question: "two" },
      { kind: "text", text: "answer" },
    );

    expect(first).toMatchObject({ id: 0, answer: "", ending: "TooSlow" });
    expect(second).toMatchObject({ id: 1, answer: "answer", ending: null });
  });

  it("ignores an event before any question", () => {
    expect(after({ kind: "text", text: "nothing asked" })).toEqual([]);
  });
});
