import { quoteStream } from "@pricing/desk-kit/quotes/quoteStreams.testkit";
import { describe, expect, it } from "vitest";
import { defaultTraderAlerts, expiringRequestsOf, readTraderAlerts, soundsFor } from "./traderAlerts";

describe("alerts of the trader", () => {
  it("reads the kept preferences, anything unreadable as the defaults", () => {
    expect(readTraderAlerts('{"sound":true,"quiet":false}')).toEqual({ sound: true, quiet: false });
    expect(readTraderAlerts('{"sound":"yes","quiet":1}')).toEqual(defaultTraderAlerts);
    expect(readTraderAlerts("not json")).toEqual(defaultTraderAlerts);
    expect(readTraderAlerts("42")).toEqual(defaultTraderAlerts);
    expect(readTraderAlerts(null)).toEqual(defaultTraderAlerts);
    expect(defaultTraderAlerts).toEqual({ sound: false, quiet: false });
  });

  it("sounds only when the sound is on and the desk is not quiet", () => {
    expect(soundsFor({ sound: true, quiet: false })).toBe(true);
    expect(soundsFor({ sound: true, quiet: true })).toBe(false);
    expect(soundsFor({ sound: false, quiet: false })).toBe(false);
  });

  it("announces an open request within its last 15 seconds, once", () => {
    const now = 1_000_000;
    const streams = [
      quoteStream({ RequestId: "soon", ExpiresAtUnixMilliseconds: now + 15_000 }),
      quoteStream({ RequestId: "later", ExpiresAtUnixMilliseconds: now + 15_001 }),
      quoteStream({ RequestId: "gone", ExpiresAtUnixMilliseconds: now }),
      quoteStream({ RequestId: "settled", Status: "Accepted", ExpiresAtUnixMilliseconds: now + 1_000 }),
      quoteStream({ RequestId: "told", ExpiresAtUnixMilliseconds: now + 1_000 }),
    ];

    expect(expiringRequestsOf(streams, now, new Set(["told"])).map((stream) => stream.RequestId)).toEqual(["soon"]);
  });
});
