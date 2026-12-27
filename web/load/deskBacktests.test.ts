import { beforeEach, describe, expect, it, vi } from "vitest";

const { counted, post, signIn } = vi.hoisted(() => {
  vi.stubGlobal("__ENV", { DESK_URL: "https://desk.example", BACKTEST_TRADER: "ada", UNDERLYING: "ETH" });
  return { counted: [] as [string, number, object | undefined][], post: vi.fn(), signIn: vi.fn() };
});

vi.mock("k6/http", () => ({ default: { post } }));
vi.mock("k6/metrics", () => {
  class CountedMetric {
    readonly name: string;
    constructor(name: string) {
      this.name = name;
    }
    add(value: number, tags?: object) {
      counted.push([this.name, value, tags]);
    }
  }
  return { Counter: CountedMetric, Trend: CountedMetric };
});
vi.mock("./deskSession.ts", () => ({ signIn }));

const minutesBetween = (from: string, to: string) => (Date.parse(to) - Date.parse(from)) / 60_000;

async function runOnce(status: number) {
  post.mockReturnValue({ status, body: "the backtester is busy", timings: { duration: 850 } });
  const { default: replayWithoutPause } = await import("./deskBacktests.ts");
  replayWithoutPause();
  return replayWithoutPause;
}

describe("a trader running backtests during the desk load", () => {
  beforeEach(() => {
    vi.resetModules();
    vi.clearAllMocks();
    counted.length = 0;
    signIn.mockReturnValue({ jar: "session of ada", username: "ada" });
  });

  it("compares hedges over a day and quoting rules over half an hour, on a market already recorded", async () => {
    await runOnce(200);

    const [hedge, quoting] = post.mock.calls.map(([address, body, parameters]) => ({
      address,
      body: JSON.parse(body),
      parameters,
    }));
    expect(hedge?.address).toBe("https://desk.example/api/backtests/hedge-comparisons");
    expect(hedge?.body.underlyingSymbol).toBe("ETH");
    expect(minutesBetween(hedge?.body.startsAt, hedge?.body.endsAt)).toBe(24 * 60);
    expect(Date.parse(hedge?.body.endsAt)).toBeLessThan(Date.now());
    expect(quoting?.address).toBe("https://desk.example/api/backtests/quoting-rules-comparisons");
    expect(minutesBetween(quoting?.body.from, quoting?.body.before)).toBe(30);
    expect(hedge?.parameters).toMatchObject({ jar: "session of ada", headers: { "X-CSRF": "1" } });
    expect(counted).toEqual([
      ["desk_backtests", 1, { comparison: "hedge-comparisons" }],
      ["desk_backtest_duration", 850, { comparison: "hedge-comparisons" }],
      ["desk_backtests", 1, { comparison: "quoting-rules-comparisons" }],
      ["desk_backtest_duration", 850, { comparison: "quoting-rules-comparisons" }],
    ]);
  });

  it("signs in once whatever the number of backtests", async () => {
    const replayAgain = await runOnce(200);
    replayAgain();

    expect(signIn).toHaveBeenCalledExactlyOnceWith("https://desk.example", "ada", "ada");
    expect(post).toHaveBeenCalledTimes(4);
  });

  it("counts a backtest the desk refused as a failure, never as a duration", async () => {
    const warned = vi.spyOn(console, "warn").mockImplementation(() => undefined);

    await runOnce(503);

    expect(counted.map(([metric]) => metric)).toEqual(["desk_backtest_failures", "desk_backtest_failures"]);
    expect(warned).toHaveBeenCalledWith("hedge-comparisons: HTTP 503 the backtester is busy");
  });

  it("stops when the trader cannot sign in", async () => {
    signIn.mockReturnValue("Keycloak refused ada (HTTP 401)");

    await expect(runOnce(200)).rejects.toThrow("Keycloak refused ada");

    expect(post).not.toHaveBeenCalled();
    expect(counted).toEqual([["desk_backtest_failures", 1, undefined]]);
  });
});
