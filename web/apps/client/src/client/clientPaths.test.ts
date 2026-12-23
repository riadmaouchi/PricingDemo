import { describe, expect, it } from "vitest";
import { clientLocationOf, clientPathOf, clientSections } from "./clientPaths";

const christmas = { underlyingSymbol: "BTC", expiryDate: "2026-12-25" };

describe("addresses of the client site", () => {
  it("name the chain a client trades by its underlying and expiry", () => {
    expect(clientPathOf("trade", christmas)).toBe("/trade/BTC/2026-12-25");
    expect(clientPathOf("trade", { underlyingSymbol: "ETH", expiryDate: "" })).toBe("/trade/ETH");
    expect(clientLocationOf("/trade/eth/2026-12-25")).toEqual({
      section: "trade",
      selection: { underlyingSymbol: "ETH", expiryDate: "2026-12-25" },
    });
    expect(clientLocationOf("/trade")).toEqual({ section: "trade", selection: null });
  });

  it("give every section a word of its own, read back as the same section", () => {
    const paths = clientSections.map((section) => clientPathOf(section, christmas));

    expect(paths).toEqual(["/markets", "/trade/BTC/2026-12-25", "/portfolio", "/workspaces", "/activity"]);
    expect(paths.map((path) => clientLocationOf(path).section)).toEqual([...clientSections]);
  });

  it("know nothing of an address the site does not have, so it opens on trading", () => {
    expect(clientLocationOf("/")).toEqual({ section: null, selection: null });
    expect(clientLocationOf("/client.html")).toEqual({ section: null, selection: null });
  });
});
