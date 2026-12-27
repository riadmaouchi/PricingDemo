import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { toast } from "sonner";
import type { DeskVolatilityMarks, UnderlyingPricingParameters } from "../chains/pricingParameters";
import { ParametersAndMarksView } from "./ParametersAndMarksView";

vi.mock("sonner", () => ({ toast: { success: vi.fn(), error: vi.fn() } }));

const hub = vi.hoisted(() => ({ invoke: vi.fn() }));
vi.mock("@pricing/desk-kit/chains/optionChainHub", () => ({
  optionChainConnection: { connected: async () => ({}) },
  invokeOnOptionChainHub: (_connection: unknown, method: string, ...args: unknown[]) => hub.invoke(method, ...args),
}));

const forced: UnderlyingPricingParameters = {
  underlyingSymbol: "ETH",
  volatility: 0.7,
  riskFreeRate: 0.04,
  dividendYield: 0,
  version: 4,
  updatedAt: "2026-12-17T09:00:00Z",
  forcesVolatility: true,
  forcesCarry: true,
  origin: "Trader",
  changedBy: "alice",
};

const calibrated: UnderlyingPricingParameters = {
  ...forced,
  underlyingSymbol: "BTC",
  volatility: 0.55,
  version: 9,
  forcesVolatility: false,
  forcesCarry: false,
  origin: "Calibration",
  changedBy: "market calibration",
  expiryHolds: [{ expiryDate: "2026-12-25", volatility: 0.62, riskFreeRate: null, dividendYield: null }],
};

const marksOf = (expiryDate: string, atTheMoneyShift: number): DeskVolatilityMarks => ({
  ExpiryDate: expiryDate,
  AtTheMoneyShift: atTheMoneyShift,
  SkewShift: 0,
  Version: atTheMoneyShift === 0 ? 0 : 3,
  Revisions:
    atTheMoneyShift === 0
      ? []
      : [
          {
            Version: 3,
            AtTheMoneyShift: atTheMoneyShift,
            SkewShift: 0,
            ChangedBy: "bob",
            ChangedAtUnixMilliseconds: Date.UTC(2026, 11, 17, 9),
            Reason: "fed tomorrow",
          },
        ],
});

type Call = { path: string; method: string; body: unknown };

function gateway(responses: { put?: number } = {}) {
  const calls: Call[] = [];
  vi.stubGlobal(
    "fetch",
    vi.fn(async (path: string, init?: RequestInit) => {
      const method = init?.method ?? "GET";
      calls.push({ path, method, body: init?.body ? JSON.parse(String(init.body)) : null });
      if (method === "PUT") {
        return new Response(null, { status: responses.put ?? 204 });
      }
      if (path === "/api/backtests/quoting-rules-studies") {
        return new Response("[]");
      }
      if (path.endsWith("/expiries")) {
        return new Response(JSON.stringify(["2026-12-25", "2027-01-29"]), { status: 200 });
      }
      return new Response(JSON.stringify([forced, calibrated]), { status: 200 });
    }),
  );
  return calls;
}

function view() {
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <ParametersAndMarksView />
    </QueryClientProvider>,
  );
}

const region = () => screen.getByRole("region", { name: i18next.t("parametersView.title") });
const rowOf = (symbol: string) => screen.getByRole("button", { name: symbol }).closest("tr") as HTMLTableRowElement;

describe("parameters and marks view", () => {
  beforeEach(() => {
    hub.invoke.mockReset();
    vi.mocked(toast.success).mockReset();
    vi.mocked(toast.error).mockReset();
  });
  afterEach(() => vi.unstubAllGlobals());

  it("lists every underlying by symbol, flags what a trader forces and offers the way back only there", async () => {
    gateway();
    view();

    await screen.findByRole("button", { name: "BTC" });
    const symbols = within(region())
      .getAllByRole("button", { expanded: false })
      .map((button) => button.textContent);
    expect(symbols).toEqual(["BTC", "ETH"]);
    expect(rowOf("ETH")).toHaveClass("parameters-row--held");
    expect(within(rowOf("ETH")).getByText(i18next.t("parametersView.forcedVolatility"))).toHaveClass(
      "parameters-badge",
    );
    expect(within(rowOf("ETH")).getByText(i18next.t("parametersView.forcedCarry"))).toBeInTheDocument();
    expect(within(rowOf("BTC")).getByText(i18next.t("parametersView.market"))).toBeInTheDocument();
    expect(rowOf("BTC")).not.toHaveClass("parameters-row--held");
    expect(within(rowOf("BTC")).queryByRole("button", { name: i18next.t("parameters.marks.backToMarket") })).toBeNull();
  });

  it("brings forced parameters back to the market with the reason typed, then reads them again", async () => {
    const calls = gateway();
    view();
    await screen.findByRole("button", { name: "ETH" });

    fireEvent.change(within(region()).getByLabelText(i18next.t("parametersView.reasonForActions")), {
      target: { value: " smile is back " },
    });
    fireEvent.click(within(rowOf("ETH")).getByRole("button", { name: i18next.t("parameters.marks.backToMarket") }));

    await waitFor(() => expect(toast.success).toHaveBeenCalled());
    const put = calls.find((call) => call.method === "PUT");
    expect(put?.path).toBe("/api/pricing-parameters/underlying-pricing-parameters/ETH");
    expect(put?.body).toEqual({
      volatility: 0.7,
      riskFreeRate: 0.04,
      dividendYield: 0,
      expectedVersion: 4,
      forcesVolatility: false,
      forcesCarry: false,
      reason: "smile is back",
    });
    await waitFor(() =>
      expect(calls.filter((call) => call.method === "GET" && call.path.endsWith("parameters"))).toHaveLength(2),
    );
  });

  it("says when the parameters changed in the meantime", async () => {
    gateway({ put: 409 });
    view();
    await screen.findByRole("button", { name: "ETH" });

    fireEvent.click(within(rowOf("ETH")).getByRole("button", { name: i18next.t("parameters.marks.backToMarket") }));

    await waitFor(() => expect(toast.error).toHaveBeenCalledWith(i18next.t("parameters.conflict")));
  });

  it("opens the marks of each expiry of an underlying and brings shifted marks back to the market", async () => {
    gateway();
    hub.invoke.mockImplementation(async (method: string, _symbol: string, expiryDate: string, ...rest: unknown[]) => {
      if (method === "DescribeDeskVolatilityMarks") {
        return marksOf(expiryDate, expiryDate === "2026-12-25" ? 3 : 0);
      }
      return { IsAccepted: true, Rejection: null, Marks: marksOf(expiryDate, 0), rest };
    });
    view();
    await screen.findByRole("button", { name: "BTC" });

    fireEvent.click(screen.getByRole("button", { name: "BTC" }));

    const marks = await screen.findByRole("table", {
      name: i18next.t("parametersView.marksOf", { underlying: "BTC" }),
    });
    expect(screen.getByRole("button", { name: "BTC" })).toHaveAttribute("aria-expanded", "true");
    await waitFor(() => expect(within(marks).getAllByRole("row")).toHaveLength(3));
    const shifted = within(marks).getByText("bob").closest("tr") as HTMLTableRowElement;
    expect(shifted).toHaveClass("parameters-row--held");
    expect(within(shifted).getByText("fed tomorrow")).toBeInTheDocument();

    fireEvent.click(within(shifted).getByRole("button", { name: i18next.t("parameters.marks.backToMarket") }));

    await waitFor(() =>
      expect(hub.invoke).toHaveBeenCalledWith("ChangeDeskVolatilityMarks", "BTC", "2026-12-25", 0, 0, 3, null),
    );
    await waitFor(() => expect(toast.success).toHaveBeenCalled());
    await waitFor(() => expect(within(marks).queryByText("bob")).toBeNull());

    fireEvent.click(screen.getByRole("button", { name: "BTC" }));
    expect(
      screen.queryByRole("table", { name: i18next.t("parametersView.marksOf", { underlying: "BTC" }) }),
    ).toBeNull();
  });

  it("names the rejection of the marks engine", async () => {
    gateway();
    hub.invoke.mockImplementation(async (method: string, _symbol: string, expiryDate: string) =>
      method === "DescribeDeskVolatilityMarks"
        ? marksOf(expiryDate, 6)
        : { IsAccepted: false, Rejection: "ReasonRequired", Marks: marksOf(expiryDate, 6) },
    );
    view();
    fireEvent.click(await screen.findByRole("button", { name: "ETH" }));
    const marks = await screen.findByRole("table", {
      name: i18next.t("parametersView.marksOf", { underlying: "ETH" }),
    });
    await waitFor(() => expect(within(marks).getAllByRole("button")).toHaveLength(2));

    fireEvent.click(within(marks).getAllByRole("button")[0] as HTMLElement);

    await waitFor(() =>
      expect(toast.error).toHaveBeenCalledWith(i18next.t("parameters.marks.rejections.ReasonRequired")),
    );
  });

  it("says when there is nothing yet or the parameters cannot be read", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn(async () => new Response("[]", { status: 200 })),
    );
    view();
    expect(await screen.findByText(i18next.t("parametersView.emptyTitle"))).toHaveClass("empty-state-title");
    expect(screen.getByText(i18next.t("parametersView.empty"))).toHaveClass("empty-state-hint");
  });

  it("alerts when the parameters are unavailable", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn(async () => new Response(null, { status: 503 })),
    );
    view();
    const alert = await screen.findByRole("alert");
    expect(alert).toHaveClass("empty-state--error");
    expect(alert).toHaveTextContent(i18next.t("parametersView.unavailable"));
    expect(alert).toHaveTextContent(i18next.t("parametersView.unavailableHint"));
  });

  it("lists the expiries an underlying forces, releases one, and forces another from typed percentages", async () => {
    const calls = gateway();
    view();
    fireEvent.click(await screen.findByRole("button", { name: "BTC" }));
    const holds = await screen.findByRole("region", {
      name: i18next.t("parametersView.expiryHolds.title", { underlying: "BTC" }),
    });

    fireEvent.click(within(holds).getByRole("button", { name: i18next.t("parameters.marks.backToMarket") }));
    await waitFor(() => expect(calls.some((call) => call.method === "PUT")).toBe(true));
    expect(calls.find((call) => call.method === "PUT")).toEqual({
      path: "/api/pricing-parameters/underlying-pricing-parameters/BTC/expiries/2026-12-25",
      method: "PUT",
      body: { volatility: null, riskFreeRate: null, dividendYield: null, expectedVersion: 9, reason: null },
    });

    const hold = within(holds).getByRole("button", { name: i18next.t("parametersView.expiryHolds.hold") });
    expect(hold).toBeDisabled();
    fireEvent.change(within(holds).getByLabelText(i18next.t("parametersView.expiryHolds.expiryDate")), {
      target: { value: "2027-01-29" },
    });
    fireEvent.change(within(holds).getByLabelText(i18next.t("parametersView.expiryHolds.riskFreeRate")), {
      target: { value: "5" },
    });
    expect(within(holds).getByRole("status")).toHaveTextContent(
      i18next.t("parametersView.expiryHolds.refusals.halfCarry"),
    );
    fireEvent.change(within(holds).getByLabelText(i18next.t("parametersView.expiryHolds.dividendYield")), {
      target: { value: "1" },
    });
    fireEvent.click(hold);

    await waitFor(() => expect(calls.filter((call) => call.method === "PUT")).toHaveLength(2));
    expect(calls.filter((call) => call.method === "PUT")[1]?.body).toEqual({
      volatility: null,
      riskFreeRate: 0.05,
      dividendYield: 0.01,
      expectedVersion: 9,
      reason: null,
    });
  });
});
