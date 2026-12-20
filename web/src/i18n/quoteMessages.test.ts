import { describe, expect, it } from "vitest";
import { en, fr } from "./messages";
import { quoteMessages } from "./quoteMessages";

describe("texts of requests for a price", () => {
  it("load with the ticket, the blotter and the grid, never with the start of either page", () => {
    expect(Object.keys(fr)).not.toContain("quotes");
    expect(Object.keys(en)).not.toContain("quotes");
    expect(Object.keys(quoteMessages.fr)).toEqual(["quotes"]);
  });

  it("carry every text in both languages", () => {
    expect(JSON.stringify(Object.keys(quoteMessages.en.quotes))).toBe(
      JSON.stringify(Object.keys(quoteMessages.fr.quotes)),
    );
    expect(quoteMessages.en.quotes.receipt.title).not.toBe(quoteMessages.fr.quotes.receipt.title);
  });
});
