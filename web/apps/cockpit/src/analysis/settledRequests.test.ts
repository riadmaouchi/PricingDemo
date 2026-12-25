import { analysedRequestOf, type SettledRequest, settledRequestsPath } from "./settledRequests";

const settled = (overrides: Partial<SettledRequest> = {}): SettledRequest => ({
  requestId: "r1",
  clientId: "client-1",
  strategyName: "Call spread",
  underlyingSymbol: "BTC",
  legs: [{ expiryDate: "2027-03-26" }, { expiryDate: "2027-01-29" }],
  quantity: 3,
  settledAt: "2026-12-24T15:30:00Z",
  outcome: "Traded",
  markOuts: [
    { horizonInMilliseconds: 10_000, deskMarkOutPerPackage: 30 },
    { horizonInMilliseconds: 60_000, deskMarkOutPerPackage: -20 },
    { horizonInMilliseconds: 1_000, deskMarkOutPerPackage: 10 },
  ],
  ...overrides,
});

describe("settled requests to analyse", () => {
  it("asks for the requests settled over the period, as many as the history answers at once", () => {
    expect(settledRequestsPath(Date.parse("2026-12-25T10:00:00Z"), 7)).toBe(
      "/api/request-history?settledFrom=2026-12-18T10%3A00%3A00.000Z&limit=500",
    );
  });

  it("counts a trade with its quantity and its last mark-out, under its nearest expiry", () => {
    expect(analysedRequestOf(settled())).toEqual({
      requestId: "r1",
      client: "client-1",
      underlying: "BTC",
      expiry: "2027-01-29",
      strategy: "Call spread",
      outcome: "Traded",
      settledAt: "2026-12-24T15:30:00Z",
      traded: 1,
      contracts: 3,
      markOut: -60,
    });
  });

  it("counts the hundred units of an index contract in the mark-out, not in the contracts", () => {
    expect(analysedRequestOf(settled({ underlyingSymbol: "SPX" }))).toMatchObject({ contracts: 3, markOut: -6_000 });
  });

  it("counts no contract and no mark-out for a request that did not trade, nor a mark-out not read yet", () => {
    expect(analysedRequestOf(settled({ outcome: "Expired" }))).toMatchObject({
      traded: 0,
      contracts: 0,
      markOut: null,
    });
    expect(analysedRequestOf(settled({ markOuts: [], legs: [] }))).toMatchObject({
      contracts: 3,
      expiry: "",
      markOut: null,
    });
  });
});
