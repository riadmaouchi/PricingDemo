import { describe, expect, it } from "vitest";
import { deskLocationOf, deskPathOf } from "./deskPaths";
import { allDeskViews } from "./TopBar";

const christmas = { underlyingSymbol: "BTC", expiryDate: "2026-12-25" };

describe("addresses of the cockpit", () => {
  it("name the chain by its underlying and its expiry, so a chain can be linked and opened again", () => {
    expect(deskPathOf("chain", christmas)).toBe("/chain/BTC/2026-12-25");
    expect(deskPathOf("chain", { underlyingSymbol: "ETH", expiryDate: "" })).toBe("/chain/ETH");
    expect(deskPathOf("chain", { underlyingSymbol: "", expiryDate: "2026-12-25" })).toBe("/chain");
    expect(deskLocationOf("/chain/btc/2026-12-25")).toEqual({ view: "chain", selection: christmas });
    expect(deskLocationOf("/chain/ETH")).toEqual({
      view: "chain",
      selection: { underlyingSymbol: "ETH", expiryDate: "" },
    });
    expect(deskLocationOf("/chain")).toEqual({ view: "chain", selection: null });
  });

  it("give every other view a word of its own, read back as the same view whatever the chain on screen", () => {
    const paths = allDeskViews.map((view) => deskPathOf(view, christmas));

    expect(paths).toEqual([
      "/station",
      "/workspaces",
      "/chain/BTC/2026-12-25",
      "/requests",
      "/positions",
      "/review",
      "/sheets",
      "/parameters",
      "/tokens",
      "/news",
      "/markets",
      "/referential",
      "/operations",
    ]);
    expect(paths.map((path) => deskLocationOf(path).view)).toEqual(allDeskViews);
    expect(deskLocationOf("/requests/").view).toBe("quoteRequests");
  });

  it("know nothing of an address the cockpit does not have, so the cockpit opens its first view", () => {
    expect(deskLocationOf("/")).toEqual({ view: null, selection: null });
    expect(deskLocationOf("/client.html")).toEqual({ view: null, selection: null });
    expect(deskLocationOf("/chain/BTC/2026-12-25/extra")).toEqual({ view: null, selection: null });
  });
});
