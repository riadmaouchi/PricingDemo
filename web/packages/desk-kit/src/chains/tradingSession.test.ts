import { nextOpeningOf } from "./tradingSession";

const at = (instant: string) => Date.parse(instant);

describe("the trading session of an index", () => {
  it.each([
    ["an hour before the opening", "2026-12-28T13:30:00Z", "2026-12-28T14:30:00Z"],
    ["on a holiday followed by a weekend", "2026-12-25T15:00:00Z", "2026-12-28T14:30:00Z"],
    ["from the close of a short day", "2026-12-24T18:00:00Z", "2026-12-28T14:30:00Z"],
    ["from the close of a full day", "2026-12-28T21:00:00Z", "2026-12-29T14:30:00Z"],
    ["late in the evening, already tomorrow in universal time", "2026-12-29T02:00:00Z", "2026-12-29T14:30:00Z"],
    ["over the weekend the clocks change", "2027-03-13T15:00:00Z", "2027-03-15T13:30:00Z"],
  ])("gives the next opening %s", (_moment, now, opening) => {
    expect(nextOpeningOf("SPX", at(now))).toBe(at(opening));
  });

  it.each([
    ["at the opening", "2026-12-28T14:30:00Z"],
    ["until the close", "2026-12-28T20:59:59Z"],
    ["until the early close of a short day", "2026-12-24T17:59:59Z"],
  ])("is open %s", (_moment, now) => {
    expect(nextOpeningOf("SPX", at(now))).toBeNull();
  });

  it("reads the day of the exchange, not the day of the browser", () => {
    vi.stubEnv("TZ", "Asia/Tokyo");

    expect(nextOpeningOf("SPX", at("2026-12-28T15:30:00Z"))).toBeNull();

    vi.unstubAllEnvs();
  });

  it("never closes a crypto market", () => {
    expect(nextOpeningOf("BTC", at("2026-12-25T15:00:00Z"))).toBeNull();
  });
});
