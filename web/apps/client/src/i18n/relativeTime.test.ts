import { formattersFor } from "@pricing/desk-kit/i18n/deskLanguage";
import { describe, expect, it } from "vitest";
import { relativeTimeOf } from "./relativeTime";

const now = Date.UTC(2026, 11, 20, 12, 0, 0);

describe("relative times", () => {
  it("says how long ago in the largest whole unit, in the language of the reader", () => {
    const french = formattersFor("fr").relativeTime;
    const english = formattersFor("en").relativeTime;

    expect(relativeTimeOf(now - 12_000, now, english)).toBe("12 sec. ago");
    expect(relativeTimeOf(now - 5 * 60_000 - 30_000, now, english)).toBe("5 min. ago");
    expect(relativeTimeOf(now - 3 * 3_600_000, now, english)).toBe("3 hr. ago");
    expect(relativeTimeOf(now - 86_400_000, now, english)).toBe("yesterday");
    expect(relativeTimeOf(now, now, english)).toBe("now");
    expect(relativeTimeOf(now + 30_000, now, english)).toBe("in 30 sec.");
    expect(relativeTimeOf(now - 12_000, now, french).replace(/\s/g, " ")).toBe("il y a 12 s");
  });
});

describe("compact amounts", () => {
  it("shorten large amounts to one decimal in the language of the reader", () => {
    expect(formattersFor("en").compactAmount.format(4_500_000)).toBe("4.5M");
    expect(formattersFor("en").compactAmount.format(250_000)).toBe("250K");
    expect(formattersFor("en").compactAmount.format(980)).toBe("980");
    expect(formattersFor("fr").compactAmount.format(4_500_000).replace(/\s/g, " ")).toBe("4,5 M");
  });
});
