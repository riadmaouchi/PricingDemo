import { describe, expect, it } from "vitest";
import { alertArrivals, type BrowserAlertPermission, type BrowserAlerts } from "./browserAlerts";

function alertsWith(permission: BrowserAlertPermission) {
  const shown: { title: string; body: string; tag: string }[] = [];
  const alerts: BrowserAlerts = {
    permission: () => permission,
    requestPermission: async () => permission,
    show: (title, body, tag) => shown.push({ title, body, tag }),
  };
  return { alerts, shown };
}

const arrivals = [
  { requestId: "r-1", text: "client-a · BTC 2026-12-25 60000 Call" },
  { requestId: "r-2", text: "client-b · ETH 2026-12-25 3000 Put" },
];

describe("browser alerts of arriving requests", () => {
  it("alerts once per arriving request, tagged by request, while the cockpit is hidden and alerts are allowed", () => {
    const { alerts, shown } = alertsWith("granted");

    expect(alertArrivals(arrivals, "New request", true, alerts)).toBe(2);

    expect(shown).toEqual([
      { title: "New request", body: arrivals[0]?.text, tag: "r-1" },
      { title: "New request", body: arrivals[1]?.text, tag: "r-2" },
    ]);
  });

  it("stays silent while the trader is looking at the cockpit, or without the trader's permission", () => {
    for (const [hidden, permission] of [
      [false, "granted"],
      [true, "default"],
      [true, "denied"],
      [true, "unsupported"],
    ] as const) {
      const { alerts, shown } = alertsWith(permission);
      expect(alertArrivals(arrivals, "New request", hidden, alerts)).toBe(0);
      expect(shown).toHaveLength(0);
    }
  });
});
