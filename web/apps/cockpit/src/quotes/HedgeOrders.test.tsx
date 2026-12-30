import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import type { HedgeOrderMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { toast } from "sonner";
import { HedgeOrders } from "./HedgeOrders";
import { hedgeOrderOf } from "./hedgeOrderMessages.testkit";

function renderOrders(
  orders: HedgeOrderMessage[],
  overrides: Partial<Record<keyof QuoteRequestClient, unknown>> = {},
  underlyingSymbol?: string,
) {
  const client = {
    describeHedgeOrders: vi.fn(async () => orders),
    pauseHedgeOrder: vi.fn(async () => hedgeOrderOf({ State: "Paused" })),
    resumeHedgeOrder: vi.fn(async () => hedgeOrderOf()),
    cancelHedgeOrder: vi.fn(async () => hedgeOrderOf({ State: "Cancelled" })),
    ...overrides,
  } as unknown as QuoteRequestClient;
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <QuoteRequestClientContext.Provider value={client}>
        <HedgeOrders {...(underlyingSymbol ? { underlyingSymbol } : {})} />
      </QuoteRequestClientContext.Provider>
    </QueryClientProvider>,
  );
  return client;
}

function orderLine(list: HTMLElement, orderId: string): HTMLElement {
  const line = list.querySelector<HTMLElement>(`[data-order-id="${orderId}"]`);
  if (line === null) {
    throw new Error(`No line for the order ${orderId}`);
  }
  return line;
}

describe("HedgeOrders", () => {
  it("shows the orders of one underlying alone when asked to", async () => {
    renderOrders(
      [hedgeOrderOf({ OrderId: "bitcoin" }), hedgeOrderOf({ OrderId: "ether", UnderlyingSymbol: "ETH" })],
      {},
      "ETH",
    );

    const list = await screen.findByRole("list", { name: i18next.t("hedgeOrders.title") });
    expect(
      within(list)
        .getAllByRole("listitem")
        .map((line) => line.dataset.orderId),
    ).toEqual(["ether"]);
  });

  it("shows each order with its progress, average, slippage against the TWAP and the actions the server allows", async () => {
    renderOrders([
      hedgeOrderOf({ OrderId: "working", Side: "Buy", AveragePrice: "50050", TimeWeightedPrice: "50000" }),
      hedgeOrderOf({ OrderId: "paused", State: "Paused", Actions: ["Resume", "Cancel"] }),
      hedgeOrderOf({ OrderId: "done", State: "Done", Filled: "2", Actions: [] }),
    ]);

    const list = await screen.findByRole("list", { name: i18next.t("hedgeOrders.title") });
    expect(
      within(list)
        .getAllByRole("listitem")
        .map((line) => line.dataset.orderId),
    ).toEqual(["working", "paused", "done"]);
    const working = orderLine(list, "working");
    const paused = orderLine(list, "paused");
    const done = orderLine(list, "done");
    expect(working).toHaveTextContent(i18next.t("hedgeOrders.state.Working"));
    expect(working.querySelector(".hedge-order-slippage")).toHaveAttribute("data-costly", "true");
    expect(within(working).getByRole("meter")).toHaveAttribute("value", "0.25");
    expect(
      within(working)
        .getAllByRole("button")
        .map((button) => button.textContent),
    ).toEqual([i18next.t("hedgeOrders.action.Pause"), i18next.t("hedgeOrders.action.Cancel")]);
    expect(
      within(paused)
        .getAllByRole("button")
        .map((button) => button.textContent),
    ).toEqual([i18next.t("hedgeOrders.action.Resume"), i18next.t("hedgeOrders.action.Cancel")]);
    expect(paused.querySelector(".hedge-order-slippage")).toBeNull();
    expect(within(done).queryAllByRole("button")).toEqual([]);
    expect(done).toHaveTextContent(i18next.t("hedgeOrders.state.Done"));
  });

  it("tells the fees an order paid, in dollars and basis points, and none while it paid nothing", async () => {
    renderOrders([
      hedgeOrderOf({ OrderId: "charged", Filled: "2", AveragePrice: "50000", Fees: "400" }),
      hedgeOrderOf({ OrderId: "free", Filled: "2", AveragePrice: "50000" }),
      hedgeOrderOf({ OrderId: "unfilled", Filled: "0", AveragePrice: null }),
    ]);

    const list = await screen.findByRole("list", { name: i18next.t("hedgeOrders.title") });
    expect(orderLine(list, "charged")).toHaveTextContent(/frais 400,00 \$ \(40(,0+)? pb\)/);
    expect(orderLine(list, "free")).not.toHaveTextContent("frais");
    expect(orderLine(list, "unfilled")).not.toHaveTextContent("frais");
  });

  it("tells the trader that a VWAP order found no volume profile and works in equal parts", async () => {
    renderOrders([
      hedgeOrderOf({ OrderId: "even", Strategy: "Vwap" }),
      hedgeOrderOf({ OrderId: "profiled", Strategy: "Vwap", FollowsVolumeProfile: true }),
      hedgeOrderOf({ OrderId: "twap" }),
    ]);

    const list = await screen.findByRole("list", { name: i18next.t("hedgeOrders.title") });
    const note = i18next.t("hedgeOrders.withoutProfile");
    expect(note).not.toBe("hedgeOrders.withoutProfile");
    expect(orderLine(list, "even")).toHaveTextContent(note);
    expect(orderLine(list, "profiled")).not.toHaveTextContent(note);
    expect(orderLine(list, "twap")).not.toHaveTextContent(note);
  });

  it("names the side, units, underlying and algorithm of each order and tells its fill, average and slippage", async () => {
    renderOrders([
      hedgeOrderOf({
        OrderId: "bought",
        Side: "Buy",
        Units: "2",
        Filled: "0.5",
        AveragePrice: "50050",
        TimeWeightedPrice: "50000",
      }),
      hedgeOrderOf({
        OrderId: "sold-well",
        Side: "Sell",
        Strategy: "Vwap",
        FollowsVolumeProfile: true,
        AveragePrice: "50050",
        TimeWeightedPrice: "50000",
      }),
      hedgeOrderOf({ OrderId: "at-the-benchmark", AveragePrice: "50000", TimeWeightedPrice: "50000" }),
      hedgeOrderOf({ OrderId: "unheard-of", State: "Suspended", Actions: [] }),
    ]);
    const list = await screen.findByRole("list", { name: i18next.t("hedgeOrders.title") });
    const bought = orderLine(list, "bought");
    const soldWell = orderLine(list, "sold-well");
    const atTheBenchmark = orderLine(list, "at-the-benchmark");

    expect(bought.querySelector(".hedge-order-terms")?.textContent).toMatch(
      new RegExp(`^${i18next.t("hedgeOrders.buy")} 2[.,]?0* BTC · TWAP$`),
    );
    expect(soldWell.querySelector(".hedge-order-terms")?.textContent).toMatch(
      new RegExp(`^${i18next.t("hedgeOrders.sell")} 2[.,]?0* BTC · VWAP$`),
    );
    expect(within(bought).getByRole("meter")).toHaveAccessibleName(/^0[.,]50* \/ 2[.,]?0* /);
    expect(bought).not.toHaveTextContent("undefined");
    expect(bought).toHaveTextContent(i18next.t("hedgeOrders.average", { price: "" }).trim());
    expect(orderLine(list, "unheard-of")).not.toHaveTextContent(i18next.t("hedgeOrders.average", { price: "" }).trim());
    expect(bought.querySelector(".hedge-order-slippage")?.textContent).toMatch(/^10[.,]?0* /);
    expect(soldWell.querySelector(".hedge-order-slippage")).toHaveAttribute("data-costly", "false");
    expect(soldWell.querySelector(".hedge-order-slippage")?.textContent).toMatch(/^[-−]10[.,]?0* /);
    expect(atTheBenchmark.querySelector(".hedge-order-slippage")).toHaveAttribute("data-costly", "false");
    expect(orderLine(list, "unheard-of").querySelector(".hedge-order-state")?.textContent).toBe("Suspended");
  });

  it("tells the share of the volume a pov order takes, and none for another", async () => {
    renderOrders([
      hedgeOrderOf({ OrderId: "pov", Strategy: "Pov", ParticipationRate: "0.25" }),
      hedgeOrderOf({ OrderId: "twap" }),
      hedgeOrderOf({ OrderId: "iceberg", Strategy: "Resting", ShownSize: "0.5" }),
    ]);
    const list = await screen.findByRole("list", { name: i18next.t("hedgeOrders.title") });

    expect(orderLine(list, "pov").querySelector(".hedge-order-terms")?.textContent).toMatch(/POV .*25/);
    expect(orderLine(list, "twap").querySelector(".hedge-order-terms")?.textContent).toMatch(/TWAP$/);
    expect(orderLine(list, "iceberg").querySelector(".hedge-order-terms")?.textContent).toContain(
      i18next.t("riskStrip.restHedge"),
    );
    expect(orderLine(list, "iceberg").querySelector(".hedge-order-terms")?.textContent).toMatch(/\(0[.,]50* /);
  });

  it("shows nothing without an order", async () => {
    const client = renderOrders([]);

    await waitFor(() => expect(client.describeHedgeOrders).toHaveBeenCalled());
    expect(screen.queryByRole("list")).toBeNull();
  });

  it("pauses, resumes and cancels an order and reads the orders again", async () => {
    const client = renderOrders([
      hedgeOrderOf({ OrderId: "working" }),
      hedgeOrderOf({ OrderId: "paused", State: "Paused", Actions: ["Resume", "Cancel"] }),
    ]);
    const list = await screen.findByRole("list", { name: i18next.t("hedgeOrders.title") });
    const working = orderLine(list, "working");
    const paused = orderLine(list, "paused");

    fireEvent.click(within(working).getByRole("button", { name: i18next.t("hedgeOrders.action.Pause") }));
    fireEvent.click(within(paused).getByRole("button", { name: i18next.t("hedgeOrders.action.Resume") }));
    fireEvent.click(within(paused).getByRole("button", { name: i18next.t("hedgeOrders.action.Cancel") }));

    await waitFor(() => expect(client.cancelHedgeOrder).toHaveBeenCalledWith("paused"));
    expect(client.pauseHedgeOrder).toHaveBeenCalledWith("working");
    expect(client.resumeHedgeOrder).toHaveBeenCalledWith("paused");
    await waitFor(() => expect(vi.mocked(client.describeHedgeOrders).mock.calls.length).toBeGreaterThan(1));
  });

  it("shows the order as the server describes it once an action is done", async () => {
    const client = renderOrders([hedgeOrderOf({ OrderId: "working" })]);
    vi.mocked(client.describeHedgeOrders).mockResolvedValue([
      hedgeOrderOf({ OrderId: "working", State: "Paused", Filled: "1", Actions: ["Resume", "Cancel"] }),
    ]);
    const list = await screen.findByRole("list", { name: i18next.t("hedgeOrders.title") });

    fireEvent.click(within(list).getByRole("button", { name: i18next.t("hedgeOrders.action.Pause") }));

    await waitFor(() =>
      expect(orderLine(list, "working").querySelector(".hedge-order-state")?.textContent).toBe(
        i18next.t("hedgeOrders.state.Paused"),
      ),
    );
    expect(within(orderLine(list, "working")).getByRole("meter")).toHaveAttribute("value", "0.5");
    expect(within(list).getByRole("button", { name: i18next.t("hedgeOrders.action.Resume") })).toBeInTheDocument();
  });

  it("says so when an order could not be changed", async () => {
    const error = vi.spyOn(toast, "error");
    renderOrders([hedgeOrderOf()], { pauseHedgeOrder: vi.fn(async () => Promise.reject(new Error("gone"))) });
    const list = await screen.findByRole("list", { name: i18next.t("hedgeOrders.title") });

    fireEvent.click(within(list).getByRole("button", { name: i18next.t("hedgeOrders.action.Pause") }));

    await waitFor(() => expect(error).toHaveBeenCalledWith(i18next.t("hedgeOrders.actionFailed")));
  });
});
