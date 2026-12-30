import { formattersFor } from "@pricing/desk-kit/i18n/deskLanguage";
import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import type { DeskQuotingMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import type { HedgeOrderRequestMessage, VenueHealthMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { toast } from "sonner";
import { hedgeOf, hedgeOrderOf } from "./hedgeOrderMessages.testkit";
import { RiskStrip } from "./RiskStrip";

function deskOf(overrides: Partial<DeskQuotingMessage>): DeskQuotingMessage {
  return {
    IsHalted: false,
    HaltedAtUnixMilliseconds: null,
    HaltedBy: null,
    Reason: null,
    Exposure: [],
    NetVegaPerVolatilityPoint: "0",
    MaximumNetDollarDeltaPerUnderlying: "5000000",
    MaximumNetVegaPerVolatilityPoint: "250000",
    WorstStressLoss: "0",
    MaximumStressLoss: "5000000",
    LargestExpiryVega: null,
    MaximumNetVegaPerExpiry: "150000",
    LargestNearExpiryLoss: null,
    NearExpiryLossToWarnAt: "100000",
    AwaitedHedges: null,
    PresentTraders: null,
    SignsAs: null,
    AbsenceHaltAtUnixMilliseconds: null,
    LiftedHalts: [],
    LimitRaises: [],
    Hedges: null,
    ...overrides,
  };
}

const venueAt = (spotPrice: number) =>
  ({ Venue: "deribit", SpotPrice: spotPrice, IsSpotFresh: true }) as unknown as VenueHealthMessage;

const haltedAt = Date.UTC(2026, 11, 3, 9, 30);

function renderStrip(desk: DeskQuotingMessage, spots: VenueHealthMessage[] = [], leavesHedgesToTheStation = false) {
  const client = {
    describeDesk: vi.fn(async () => desk),
    reportPresence: vi.fn(async () => {}),
    haltQuoting: vi.fn(async () => 2),
    resumeQuoting: vi.fn(async () => {}),
    describeHedgeOrders: vi.fn(async () => []),
    startHedgeOrder: vi.fn(async (request: HedgeOrderRequestMessage) =>
      hedgeOrderOf({ UnderlyingSymbol: request.UnderlyingSymbol, Side: request.Side, Units: request.Units }),
    ),
    hedge: vi.fn(async (underlyingSymbol: string, side: string, units: string) => ({
      IsExecuted: true,
      Refusal: null,
      Hedge: {
        HedgeId: "hedge-1",
        UnderlyingSymbol: underlyingSymbol,
        Side: side,
        Units: units,
        Price: "46920",
        Venue: "simulated",
        ExecutedAtUnixMilliseconds: 0,
        DecidedBy: "alice",
        Fees: "0",
        Shares: [],
      },
    })),
  } as unknown as QuoteRequestClient;
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <QuoteRequestClientContext.Provider value={client}>
        <RiskStrip readVenueHealth={async () => spots} leavesHedgesToTheStation={leavesHedgesToTheStation} />
      </QuoteRequestClientContext.Provider>
    </QueryClientProvider>,
  );
  return client;
}

describe("RiskStrip", () => {
  it("keeps to the limits above the station, each told whole on demand, and leaves the hedges to its book", async () => {
    const client = renderStrip(
      deskOf({ Exposure: [{ UnderlyingSymbol: "BTC", DollarDelta: "-4500000", VegaPerVolatilityPoint: "0" }] }),
      [venueAt(50_000)],
      true,
    );

    const strip = await screen.findByRole("region", { name: i18next.t("riskStrip.title") });
    const [delta] = within(strip).getAllByRole("listitem") as [HTMLElement];
    expect(delta.querySelector("data")?.textContent).toMatch(/^90\s?%$/);
    expect(delta.querySelector("data")).toHaveAttribute("value", "-4500000");
    const told = within(delta).getByRole("meter").getAttribute("aria-label") as string;
    expect(told).toMatch(/4,5.*5.*90/);
    expect(delta).toHaveAttribute("title", told);
    expect(within(strip).queryByRole("button", { name: i18next.t("riskStrip.sendHedge") })).toBeNull();
    expect(client.describeHedgeOrders).not.toHaveBeenCalled();
    expect(within(strip).getByRole("button", { name: i18next.t("blotter.haltOpen") })).toBeInTheDocument();
  });

  it("shows each underlying delta, the net vega and the worst stress loss against their limits", async () => {
    renderStrip(
      deskOf({
        Exposure: [{ UnderlyingSymbol: "BTC", DollarDelta: "-4500000", VegaPerVolatilityPoint: "-200" }],
        NetVegaPerVolatilityPoint: "-1000",
        WorstStressLoss: "5500000",
      }),
    );

    const strip = await screen.findByRole("region", { name: i18next.t("riskStrip.title") });
    const limits = within(strip).getAllByRole("listitem");
    expect(limits.map((limit) => limit.dataset.level)).toEqual(["close", "comfortable", "beyond"]);
    expect(limits.map((limit) => limit.querySelector(".risk-strip-name")?.textContent)).toEqual([
      i18next.t("riskStrip.delta", { underlying: "BTC" }),
      i18next.t("riskStrip.netVega"),
      i18next.t("riskStrip.stressLoss"),
    ]);
    expect(limits[0]).toHaveTextContent(/90/);
    expect(within(strip).getByRole("status")).toHaveTextContent(i18next.t("riskStrip.quoting"));
    expect(within(limits[0] as HTMLElement).getByRole("meter")).toHaveAttribute("value", "0.9");
  });

  it("names the expiry that carries the most vega and measures it against its own limit", async () => {
    renderStrip(
      deskOf({
        LargestExpiryVega: { UnderlyingSymbol: "BTC", ExpiryDate: "2027-01-29", VegaPerVolatilityPoint: "-135000" },
      }),
    );

    const name = await screen.findByText(
      i18next.t("riskStrip.expiryVega", {
        underlying: "BTC",
        expiry: formattersFor("fr").expiry.format(new Date("2027-01-29T00:00:00Z")),
      }),
    );
    expect(name.closest("li")).toHaveAttribute("data-level", "close");
  });

  it("says when quoting is halted and when the desk holds nothing", async () => {
    renderStrip(deskOf({ IsHalted: true, HaltedBy: "alice", Reason: "venue outage" }));

    const strip = await screen.findByRole("region", { name: i18next.t("riskStrip.title") });
    expect(strip).toHaveAttribute("data-halted", "true");
    expect(within(strip).getByRole("status")).toHaveTextContent(i18next.t("riskStrip.halted"));
    expect(strip).toHaveTextContent(i18next.t("riskStrip.flat"));
  });

  it("shows nothing until the desk answers", () => {
    const client = {
      describeDesk: vi.fn(() => new Promise<DeskQuotingMessage>(() => {})),
      reportPresence: vi.fn(async () => {}),
    } as unknown as QuoteRequestClient;
    render(
      <QuoteRequestClientContext.Provider value={client}>
        <RiskStrip />
      </QuoteRequestClientContext.Provider>,
    );

    expect(screen.queryByRole("region")).toBeNull();
  });

  it("follows the desk as it changes, and keeps what it shows when a refresh fails", async () => {
    vi.useFakeTimers({ toFake: ["setInterval", "clearInterval"] });
    const describeDesk = vi
      .fn<() => Promise<DeskQuotingMessage>>()
      .mockResolvedValueOnce(deskOf({}))
      .mockResolvedValueOnce(
        deskOf({ Exposure: [{ UnderlyingSymbol: "ETH", DollarDelta: "5000000", VegaPerVolatilityPoint: "1" }] }),
      )
      .mockRejectedValueOnce(new Error("gateway down"))
      .mockResolvedValue(deskOf({ IsHalted: true }));
    render(
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <QuoteRequestClientContext.Provider
          value={{ describeDesk, reportPresence: async () => {} } as unknown as QuoteRequestClient}
        >
          <RiskStrip readVenueHealth={async () => []} />
        </QuoteRequestClientContext.Provider>
      </QueryClientProvider>,
    );
    const strip = await screen.findByRole("region", { name: i18next.t("riskStrip.title") });
    expect(strip).toHaveTextContent(i18next.t("riskStrip.flat"));

    await act(async () => {
      vi.advanceTimersByTime(3_000);
    });
    expect(within(strip).getAllByRole("listitem")[0]?.dataset.level).toBe("beyond");

    await act(async () => {
      vi.advanceTimersByTime(3_000);
    });
    expect(within(strip).getAllByRole("listitem")[0]).toHaveTextContent(/ETH/);

    await act(async () => {
      vi.advanceTimersByTime(3_000);
    });
    expect(strip).toHaveAttribute("data-halted", "true");
    vi.useRealTimers();
  });

  it("carries the exact net delta of an underlying, with its sign, behind the rounded one", async () => {
    renderStrip(
      deskOf({ Exposure: [{ UnderlyingSymbol: "BTC", DollarDelta: "-1234567.8", VegaPerVolatilityPoint: "-200" }] }),
    );
    const strip = await screen.findByRole("region", { name: i18next.t("riskStrip.title") });

    const line = within(strip)
      .getAllByRole("listitem")
      .find((limit) => limit.textContent?.includes("BTC"));
    expect(line?.querySelector("data")).toHaveAttribute("value", "-1234568");
  });

  it("speaks the trader's language once it changes", async () => {
    renderStrip(
      deskOf({ Exposure: [{ UnderlyingSymbol: "BTC", DollarDelta: "-1000000", VegaPerVolatilityPoint: "-200" }] }),
    );
    const strip = await screen.findByRole("region", { name: i18next.t("riskStrip.title") });

    await act(async () => {
      await i18next.changeLanguage("en");
    });
    expect(strip).toHaveAccessibleName("Desk risk");
    expect(strip).toHaveTextContent("Quoting");

    await act(async () => {
      await i18next.changeLanguage("fr");
    });
    expect(strip).toHaveTextContent("Cotation ouverte");
  });

  it("halts quoting from the strip with a reason, and tells how many prices were pulled", async () => {
    const success = vi.spyOn(toast, "success");
    const client = renderStrip(deskOf({}));
    fireEvent.click(await screen.findByRole("button", { name: new RegExp(i18next.t("blotter.haltOpen")) }));
    fireEvent.change(screen.getByLabelText(i18next.t("blotter.haltReason")), { target: { value: "venue outage" } });
    fireEvent.click(screen.getByRole("button", { name: i18next.t("blotter.halt") }));

    await waitFor(() => expect(client.haltQuoting).toHaveBeenCalledWith("venue outage"));
    await waitFor(() => expect(client.describeDesk).toHaveBeenCalledTimes(2));
    expect(success).toHaveBeenCalledWith(i18next.t("blotter.haltedCount", { count: 2 }));
  });

  it("resumes quoting from the strip once the desk is halted", async () => {
    const client = renderStrip(deskOf({ IsHalted: true }));

    fireEvent.click(await screen.findByRole("button", { name: i18next.t("blotter.resumeQuoting") }));

    await waitFor(() => expect(client.resumeQuoting).toHaveBeenCalled());
  });

  it("keeps the strip as it was when the halt is refused", async () => {
    const client = renderStrip(deskOf({}));
    vi.mocked(client.haltQuoting).mockRejectedValueOnce(new Error("refused"));
    fireEvent.click(await screen.findByRole("button", { name: new RegExp(i18next.t("blotter.haltOpen")) }));
    fireEvent.change(screen.getByLabelText(i18next.t("blotter.haltReason")), { target: { value: "venue outage" } });
    fireEvent.click(screen.getByRole("button", { name: i18next.t("blotter.halt") }));

    await waitFor(() => expect(client.haltQuoting).toHaveBeenCalled());
    expect(screen.getByRole("dialog")).toBeInTheDocument();
  });

  it("proposes the hedge of each underlying delta in units at the composite spot, and none below a hundred dollars", async () => {
    renderStrip(
      deskOf({
        Exposure: [
          { UnderlyingSymbol: "BTC", DollarDelta: "33783", VegaPerVolatilityPoint: "-10" },
          { UnderlyingSymbol: "ETH", DollarDelta: "-50", VegaPerVolatilityPoint: "0" },
        ],
      }),
      [venueAt(46_920)],
    );

    const hedge = await screen.findByText(/BTC/, { selector: ".risk-strip-hedge" });
    expect(hedge).toHaveAttribute("data-side", "Sell");
    expect(hedge.textContent).toContain(
      i18next.t("riskStrip.hedgeSell", { underlying: "BTC", units: "", dollars: "" }).split(" ")[0],
    );
    expect(screen.queryAllByText(/ETH/, { selector: ".risk-strip-hedge" })).toHaveLength(0);
  });

  it("sends the proposed hedge in one click, tells where it was done and reads the desk again", async () => {
    const announce = vi.spyOn(toast, "success");
    const client = renderStrip(
      deskOf({ Exposure: [{ UnderlyingSymbol: "BTC", DollarDelta: "46920", VegaPerVolatilityPoint: "0" }] }),
      [venueAt(46_920)],
    );
    const hedge = await screen.findByText(/BTC/, { selector: ".risk-strip-hedge" });
    const reads = vi.mocked(client.describeDesk).mock.calls.length;

    fireEvent.click(within(hedge).getByRole("button", { name: i18next.t("riskStrip.sendHedge") }));

    await waitFor(() => expect(client.hedge).toHaveBeenCalledWith("BTC", "Sell", "1"));
    await waitFor(() => expect(announce).toHaveBeenCalledOnce());
    expect(announce.mock.calls[0]?.[0]).toContain("simulated");
    await waitFor(() => expect(vi.mocked(client.describeDesk).mock.calls.length).toBeGreaterThan(reads));
    expect(announce.mock.calls[0]?.[1]).toBeUndefined();
    announce.mockRestore();
  });

  it("tells the fees of a hedge filled on order books in its notice, and those of the latest hedges in the strip", async () => {
    const announce = vi.spyOn(toast, "success");
    const client = renderStrip(
      deskOf({
        Exposure: [{ UnderlyingSymbol: "BTC", DollarDelta: "46920", VegaPerVolatilityPoint: "0" }],
        Hedges: [hedgeOf()],
      }),
      [venueAt(46_920)],
    );
    vi.mocked(client.hedge).mockResolvedValue({ IsExecuted: true, Refusal: null, Hedge: hedgeOf() });
    const hedge = await screen.findByText(/BTC/, { selector: ".risk-strip-hedge" });
    expect(screen.getByText(/^Frais des dernières couvertures/)).toHaveTextContent("800,00");

    fireEvent.click(within(hedge).getByRole("button", { name: i18next.t("riskStrip.sendHedge") }));

    await waitFor(() => expect(announce).toHaveBeenCalledOnce());
    expect(announce.mock.calls[0]?.[1]).toEqual({ description: expect.stringContaining("800,00") });
    announce.mockRestore();
  });

  it("works the proposed hedge over time with the algorithm, duration and limit the trader chose", async () => {
    const announce = vi.spyOn(toast, "success");
    const client = renderStrip(
      deskOf({ Exposure: [{ UnderlyingSymbol: "BTC", DollarDelta: "46920", VegaPerVolatilityPoint: "0" }] }),
      [venueAt(46_920)],
    );
    const hedge = await screen.findByText(/BTC/, { selector: ".risk-strip-hedge" });

    fireEvent.click(within(hedge).getByRole("button", { name: i18next.t("riskStrip.workHedge") }));
    fireEvent.click(await screen.findByRole("radio", { name: "VWAP" }));
    fireEvent.change(screen.getByLabelText(i18next.t("riskStrip.hedgeDuration")), { target: { value: "45" } });
    fireEvent.change(screen.getByLabelText(i18next.t("riskStrip.hedgeLimit")), { target: { value: "46800.5" } });
    fireEvent.click(screen.getByRole("button", { name: i18next.t("riskStrip.startHedgeOrder") }));

    await waitFor(() =>
      expect(client.startHedgeOrder).toHaveBeenCalledWith({
        UnderlyingSymbol: "BTC",
        Side: "Sell",
        Units: "1",
        Strategy: "Vwap",
        DurationInMinutes: 45,
        LimitPrice: "46800.5",
        ParticipationRate: null,
        ShownSize: null,
      }),
    );
    await waitFor(() => expect(announce).toHaveBeenCalledOnce());
    expect(announce.mock.calls[0]?.[0]).toContain("VWAP");
    await waitFor(() =>
      expect(screen.queryByRole("button", { name: i18next.t("riskStrip.startHedgeOrder") })).toBeNull(),
    );
    announce.mockRestore();
  });

  it("starts a TWAP over 30 minutes without a limit unless told otherwise, and refuses a duration it cannot read", async () => {
    const refused = vi.spyOn(toast, "error");
    const client = renderStrip(
      deskOf({ Exposure: [{ UnderlyingSymbol: "BTC", DollarDelta: "-46920", VegaPerVolatilityPoint: "0" }] }),
      [venueAt(46_920)],
    );
    const hedge = await screen.findByText(/BTC/, { selector: ".risk-strip-hedge" });
    fireEvent.click(within(hedge).getByRole("button", { name: i18next.t("riskStrip.workHedge") }));
    const duration = await screen.findByLabelText(i18next.t("riskStrip.hedgeDuration"));

    fireEvent.change(duration, { target: { value: "0" } });
    fireEvent.click(screen.getByRole("button", { name: i18next.t("riskStrip.startHedgeOrder") }));
    expect(refused).toHaveBeenCalledWith(i18next.t("riskStrip.hedgeOrderInvalid"));
    fireEvent.change(duration, { target: { value: "30" } });
    fireEvent.change(screen.getByLabelText(i18next.t("riskStrip.hedgeLimit")), { target: { value: "abc" } });
    fireEvent.click(screen.getByRole("button", { name: i18next.t("riskStrip.startHedgeOrder") }));
    expect(refused).toHaveBeenCalledTimes(2);
    expect(client.startHedgeOrder).not.toHaveBeenCalled();
    fireEvent.change(screen.getByLabelText(i18next.t("riskStrip.hedgeLimit")), { target: { value: " " } });
    fireEvent.click(screen.getByRole("button", { name: i18next.t("riskStrip.startHedgeOrder") }));

    await waitFor(() =>
      expect(client.startHedgeOrder).toHaveBeenCalledWith({
        UnderlyingSymbol: "BTC",
        Side: "Buy",
        Units: "1",
        Strategy: "Twap",
        DurationInMinutes: 30,
        LimitPrice: null,
        ParticipationRate: null,
        ShownSize: null,
      }),
    );
    refused.mockRestore();
  });

  it("asks for the share of the volume only of a pov hedge, refuses one it cannot read and sends it as a rate", async () => {
    const refused = vi.spyOn(toast, "error");
    const client = renderStrip(
      deskOf({ Exposure: [{ UnderlyingSymbol: "BTC", DollarDelta: "46920", VegaPerVolatilityPoint: "0" }] }),
      [venueAt(46_920)],
    );
    vi.mocked(client.startHedgeOrder).mockResolvedValueOnce(
      hedgeOrderOf({ State: "Refused", Refusal: "VolumeNotAvailable", Actions: [] }),
    );
    const hedge = await screen.findByText(/BTC/, { selector: ".risk-strip-hedge" });
    fireEvent.click(within(hedge).getByRole("button", { name: i18next.t("riskStrip.workHedge") }));
    await screen.findByRole("radio", { name: "POV" });
    expect(screen.queryByLabelText(i18next.t("riskStrip.hedgeParticipation"))).toBeNull();

    fireEvent.click(screen.getByRole("radio", { name: "POV" }));
    const share = screen.getByLabelText(i18next.t("riskStrip.hedgeParticipation"));
    expect(share).toHaveValue("10");
    fireEvent.change(share, { target: { value: "60" } });
    fireEvent.click(screen.getByRole("button", { name: i18next.t("riskStrip.startHedgeOrder") }));
    expect(refused).toHaveBeenCalledWith(i18next.t("riskStrip.hedgeParticipationInvalid"));
    expect(client.startHedgeOrder).not.toHaveBeenCalled();
    fireEvent.change(share, { target: { value: "25" } });
    fireEvent.click(screen.getByRole("button", { name: i18next.t("riskStrip.startHedgeOrder") }));

    await waitFor(() =>
      expect(client.startHedgeOrder).toHaveBeenCalledWith({
        UnderlyingSymbol: "BTC",
        Side: "Sell",
        Units: "1",
        Strategy: "Pov",
        DurationInMinutes: 30,
        LimitPrice: null,
        ParticipationRate: "0.25",
        ShownSize: null,
      }),
    );
    await waitFor(() =>
      expect(refused).toHaveBeenLastCalledWith(
        i18next.t("riskStrip.hedgeOrderRefused", {
          reason: i18next.t("riskStrip.hedgeOrderRefusals.VolumeNotAvailable"),
        }),
      ),
    );
    refused.mockRestore();
  });

  it("rests a hedge at a limit it asks for, showing part of its size when told to", async () => {
    const refused = vi.spyOn(toast, "error");
    const client = renderStrip(
      deskOf({ Exposure: [{ UnderlyingSymbol: "BTC", DollarDelta: "46920", VegaPerVolatilityPoint: "0" }] }),
      [venueAt(46_920)],
    );
    const hedge = await screen.findByText(/BTC/, { selector: ".risk-strip-hedge" });
    fireEvent.click(within(hedge).getByRole("button", { name: i18next.t("riskStrip.workHedge") }));
    fireEvent.click(await screen.findByRole("radio", { name: i18next.t("riskStrip.restHedge") }));
    const start = () => fireEvent.click(screen.getByRole("button", { name: i18next.t("riskStrip.startHedgeOrder") }));

    start();
    expect(refused).toHaveBeenLastCalledWith(i18next.t("riskStrip.hedgeRestingInvalid"));
    fireEvent.change(screen.getByLabelText(i18next.t("riskStrip.hedgeRestingLimit")), { target: { value: "47000" } });
    fireEvent.change(screen.getByLabelText(i18next.t("riskStrip.hedgeShown")), { target: { value: "some" } });
    start();
    expect(refused).toHaveBeenCalledTimes(2);
    expect(client.startHedgeOrder).not.toHaveBeenCalled();
    fireEvent.change(screen.getByLabelText(i18next.t("riskStrip.hedgeShown")), { target: { value: "0.2" } });
    start();

    await waitFor(() =>
      expect(client.startHedgeOrder).toHaveBeenCalledWith({
        UnderlyingSymbol: "BTC",
        Side: "Sell",
        Units: "1",
        Strategy: "Resting",
        DurationInMinutes: 30,
        LimitPrice: "47000",
        ParticipationRate: null,
        ShownSize: "0.2",
      }),
    );
    refused.mockRestore();
  });

  it("tells why the desk refused to work a hedge", async () => {
    const refused = vi.spyOn(toast, "error");
    const client = renderStrip(
      deskOf({ Exposure: [{ UnderlyingSymbol: "BTC", DollarDelta: "46920", VegaPerVolatilityPoint: "0" }] }),
      [venueAt(46_920)],
    );
    vi.mocked(client.startHedgeOrder).mockResolvedValueOnce(
      hedgeOrderOf({ State: "Refused", Refusal: "DeadlinePassed", Actions: [] }),
    );
    const hedge = await screen.findByText(/BTC/, { selector: ".risk-strip-hedge" });
    fireEvent.click(within(hedge).getByRole("button", { name: i18next.t("riskStrip.workHedge") }));

    fireEvent.click(await screen.findByRole("button", { name: i18next.t("riskStrip.startHedgeOrder") }));

    await waitFor(() =>
      expect(refused).toHaveBeenCalledWith(i18next.t("riskStrip.hedgeOrderRefused", { reason: "DeadlinePassed" })),
    );
    vi.mocked(client.startHedgeOrder).mockRejectedValueOnce(new Error("hub down"));
    fireEvent.click(screen.getByRole("button", { name: i18next.t("riskStrip.startHedgeOrder") }));
    await waitFor(() => expect(refused).toHaveBeenCalledTimes(2));
    refused.mockRestore();
  });

  it("says when the hedge could not be done", async () => {
    const refused = vi.spyOn(toast, "error");
    const client = renderStrip(
      deskOf({ Exposure: [{ UnderlyingSymbol: "BTC", DollarDelta: "-46920", VegaPerVolatilityPoint: "0" }] }),
      [venueAt(46_920)],
    );
    vi.mocked(client.hedge).mockResolvedValueOnce({ IsExecuted: false, Refusal: "NoVenuePrice", Hedge: null });
    const hedge = await screen.findByText(/BTC/, { selector: ".risk-strip-hedge" });

    fireEvent.click(within(hedge).getByRole("button", { name: i18next.t("riskStrip.sendHedge") }));

    await waitFor(() => expect(refused).toHaveBeenCalledWith(i18next.t("riskStrip.hedgeRefused")));
    expect(client.hedge).toHaveBeenCalledWith("BTC", "Buy", "1");
    refused.mockRestore();
  });

  it("tells not to send again a hedge that waits for the answer of a venue", async () => {
    const warned = vi.spyOn(toast, "warning");
    const client = renderStrip(
      deskOf({ Exposure: [{ UnderlyingSymbol: "BTC", DollarDelta: "-46920", VegaPerVolatilityPoint: "0" }] }),
      [venueAt(46_920)],
    );
    vi.mocked(client.hedge).mockResolvedValueOnce({ IsExecuted: false, Refusal: "AwaitingVenue", Hedge: null });
    const hedge = await screen.findByText(/BTC/, { selector: ".risk-strip-hedge" });

    fireEvent.click(within(hedge).getByRole("button", { name: i18next.t("riskStrip.sendHedge") }));

    await waitFor(() => expect(warned).toHaveBeenCalledWith(i18next.t("riskStrip.hedgeAwaited")));
    warned.mockRestore();
  });

  it("warns, and alerts the browser while the cockpit is hidden, when a limit rises past 80 % then beyond", async () => {
    vi.useFakeTimers({ toFake: ["setInterval", "clearInterval"] });
    const shown: string[] = [];
    const alerts = {
      permission: () => "granted" as const,
      requestPermission: async () => "granted" as const,
      show: (_title: string, body: string) => {
        shown.push(body);
      },
    };
    const describeDesk = vi
      .fn<() => Promise<DeskQuotingMessage>>()
      .mockResolvedValueOnce(
        deskOf({ Exposure: [{ UnderlyingSymbol: "BTC", DollarDelta: "1000000", VegaPerVolatilityPoint: "0" }] }),
      )
      .mockResolvedValue(
        deskOf({ Exposure: [{ UnderlyingSymbol: "BTC", DollarDelta: "4500000", VegaPerVolatilityPoint: "0" }] }),
      );
    const hidden = vi.spyOn(document, "visibilityState", "get").mockReturnValue("hidden");
    render(
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <QuoteRequestClientContext.Provider
          value={{ describeDesk, reportPresence: async () => {} } as unknown as QuoteRequestClient}
        >
          <RiskStrip readVenueHealth={async () => []} alerts={alerts} />
        </QuoteRequestClientContext.Provider>
      </QueryClientProvider>,
    );
    await screen.findByRole("region", { name: i18next.t("riskStrip.title") });
    expect(shown).toEqual([]);

    await act(async () => {
      vi.advanceTimersByTime(3_000);
    });

    expect(shown).toEqual([
      i18next.t("riskStrip.limitClose", { limit: i18next.t("riskStrip.delta", { underlying: "BTC" }) }),
    ]);
    hidden.mockRestore();
    vi.useRealTimers();
  });

  it("reports the trader present on arrival, counts down an absence and lets the trader say it is there", async () => {
    const client = renderStrip(deskOf({ AbsenceHaltAtUnixMilliseconds: Date.now() + 25_000, Hedges: null }));

    const countdown = await screen.findByRole("alert");
    expect(countdown).toHaveTextContent(i18next.t("riskStrip.absenceCountdown", { seconds: 25 }));
    fireEvent.click(within(countdown).getByRole("button", { name: i18next.t("riskStrip.imHere") }));

    await waitFor(() => expect(client.reportPresence).toHaveBeenCalledTimes(2));
  });

  it("says the desk stopped because no trader was there", async () => {
    renderStrip(
      deskOf({
        IsHalted: true,
        HaltedAtUnixMilliseconds: haltedAt,
        Reason: "reason:noTraderPresent",
        HaltedBy: "presence watch",
      }),
    );

    expect(
      await screen.findByText(
        i18next.t("riskStrip.haltedNoTrader", { time: formattersFor("fr").time.format(haltedAt) }),
      ),
    ).toBeInTheDocument();
    expect(screen.queryByText(/presence watch/)).not.toBeInTheDocument();
  });

  it("says who halted the desk, when and why", async () => {
    renderStrip(
      deskOf({ IsHalted: true, HaltedAtUnixMilliseconds: haltedAt, Reason: "venue outage", HaltedBy: "alice" }),
    );

    expect(
      await screen.findByText(
        i18next.t("blotter.halted", {
          by: "alice",
          time: formattersFor("fr").time.format(haltedAt),
          reason: "venue outage",
        }),
      ),
    ).toBeInTheDocument();
  });
});
