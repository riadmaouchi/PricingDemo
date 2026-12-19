import { describe, expect, it } from "vitest";
import { formattersFor } from "./deskLanguage";
import { chainNameOf, expiryNameOf, optionNameOf } from "./optionNames";

const call = { underlyingSymbol: "BTC", expiryDate: "2026-12-25", strike: 47_000, right: "Call" };

describe("names of options on the desk", () => {
  it("name an option the same way everywhere, in the language of the reader", () => {
    expect(optionNameOf(call, formattersFor("en"))).toBe("BTC Dec 25, 26 47,000 C");
    expect(optionNameOf({ ...call, right: "Put", strike: 2_950.5 }, formattersFor("en"))).toBe(
      "BTC Dec 25, 26 2,950.5 P",
    );
    expect(optionNameOf(call, formattersFor("fr"))).toBe(
      `BTC 25 déc. 26 ${formattersFor("fr").strike.format(47_000)} C`,
    );
  });

  it("name a chain by its underlying and its expiry, whatever the time zone of the reader", () => {
    expect(chainNameOf("ETH", "2027-01-01", formattersFor("en"))).toBe("ETH Jan 01, 27");
    expect(expiryNameOf("2026-12-25", formattersFor("fr"))).toBe("25 déc. 26");
  });

  it("show an expiry it cannot read as it came", () => {
    expect(expiryNameOf("soon", formattersFor("en"))).toBe("soon");
    expect(expiryNameOf("", formattersFor("en"))).toBe("");
  });
});
