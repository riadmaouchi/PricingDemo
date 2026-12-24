import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import type { ParentOrderMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { toast } from "sonner";
import { DeskParentOrders } from "./DeskParentOrders";
import { deskParentOrderOf } from "./deskParentOrderMessages.testkit";

function renderOrders(
  orders: ParentOrderMessage[],
  overrides: Partial<Record<keyof QuoteRequestClient, unknown>> = {},
) {
  const client = {
    describeDeskParentOrders: vi.fn(async () => orders),
    pauseParentOrder: vi.fn(async () => deskParentOrderOf({ State: "Paused" })),
    resumeParentOrder: vi.fn(async () => deskParentOrderOf()),
    stopParentOrder: vi.fn(async () => deskParentOrderOf({ State: "Stopped" })),
    ...overrides,
  } as unknown as QuoteRequestClient;
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <QuoteRequestClientContext.Provider value={client}>
        <DeskParentOrders />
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

const title = () => i18next.t("parentOrders.title");

describe("DeskParentOrders", () => {
  it("names the client and the terms of each order, with what is done, its average, its limit, its state and actions", async () => {
    renderOrders([
      deskParentOrderOf({ OrderId: "done", State: "Done", QuantityDone: "20", AveragePrice: "1250.5", Actions: [] }),
      deskParentOrderOf({ OrderId: "working", LimitPrice: "1300" }),
      deskParentOrderOf({
        OrderId: "paused",
        State: "Paused",
        Side: "Sell",
        ClientName: null,
        Actions: ["Resume", "Stop"],
      }),
      deskParentOrderOf({ OrderId: "unknown", State: "Suspended", Actions: [] }),
    ]);

    const list = await screen.findByRole("region", { name: title() });
    expect(
      within(list)
        .getAllByRole("listitem")
        .map((line) => line.dataset.orderId),
    ).toEqual(["working", "paused", "done", "unknown"]);
    const working = orderLine(list, "working");
    const paused = orderLine(list, "paused");
    const done = orderLine(list, "done");
    expect(working.querySelector(".desk-parent-order-terms")?.textContent).toMatch(
      new RegExp(`^Acme Fund · ${i18next.t("parentOrders.buy")} 20 BTC .+ Call$`),
    );
    expect(paused.querySelector(".desk-parent-order-terms")?.textContent).toMatch(
      new RegExp(`^client-1 · ${i18next.t("parentOrders.sell")} 20 BTC `),
    );
    expect(within(working).getByRole("meter")).toHaveAttribute("value", "0.25");
    expect(within(working).getByRole("meter")).toHaveAccessibleName(/^5 \/ 20 /);
    expect(working).toHaveTextContent(i18next.t("parentOrders.limit", { price: "" }).trim());
    expect(working).not.toHaveTextContent(i18next.t("parentOrders.average", { price: "" }).trim());
    expect(done).toHaveTextContent(i18next.t("parentOrders.average", { price: "" }).trim());
    expect(done).not.toHaveTextContent(i18next.t("parentOrders.limit", { price: "" }).trim());
    expect(done).toHaveTextContent(i18next.t("parentOrders.state.Done"));
    expect(
      within(working)
        .getAllByRole("button")
        .map((button) => button.textContent),
    ).toEqual([i18next.t("parentOrders.action.Pause"), i18next.t("parentOrders.action.Stop")]);
    expect(
      within(paused)
        .getAllByRole("button")
        .map((button) => button.textContent),
    ).toEqual([i18next.t("parentOrders.action.Resume"), i18next.t("parentOrders.action.Stop")]);
    expect(within(done).queryAllByRole("button")).toEqual([]);
    expect(orderLine(list, "unknown").querySelector(".desk-parent-order-state")?.textContent).toBe("Suspended");
  });

  it("shows nothing without an order", async () => {
    const client = renderOrders([]);

    await waitFor(() => expect(client.describeDeskParentOrders).toHaveBeenCalled());
    expect(screen.queryByRole("region")).toBeNull();
  });

  it("pauses, resumes and stops an order and shows it as the server describes it then", async () => {
    const client = renderOrders([
      deskParentOrderOf({ OrderId: "working" }),
      deskParentOrderOf({ OrderId: "paused", State: "Paused", Actions: ["Resume", "Stop"] }),
    ]);
    const list = await screen.findByRole("region", { name: title() });
    vi.mocked(client.describeDeskParentOrders).mockResolvedValue([
      deskParentOrderOf({ OrderId: "working", State: "Paused", QuantityDone: "10", Actions: ["Resume", "Stop"] }),
    ]);

    fireEvent.click(
      within(orderLine(list, "working")).getByRole("button", { name: i18next.t("parentOrders.action.Pause") }),
    );
    fireEvent.click(
      within(orderLine(list, "paused")).getByRole("button", { name: i18next.t("parentOrders.action.Resume") }),
    );
    fireEvent.click(
      within(orderLine(list, "paused")).getByRole("button", { name: i18next.t("parentOrders.action.Stop") }),
    );

    await waitFor(() => expect(client.stopParentOrder).toHaveBeenCalledWith("paused"));
    expect(client.pauseParentOrder).toHaveBeenCalledWith("working");
    expect(client.resumeParentOrder).toHaveBeenCalledWith("paused");
    await waitFor(() => expect(within(list).getAllByRole("listitem")).toHaveLength(1));
    expect(within(orderLine(list, "working")).getByRole("meter")).toHaveAttribute("value", "0.5");
  });

  it("says so when an order could not be changed", async () => {
    const error = vi.spyOn(toast, "error");
    renderOrders([deskParentOrderOf()], { stopParentOrder: vi.fn(async () => Promise.reject(new Error("gone"))) });
    const list = await screen.findByRole("region", { name: title() });

    fireEvent.click(within(list).getByRole("button", { name: i18next.t("parentOrders.action.Stop") }));

    await waitFor(() => expect(error).toHaveBeenCalledWith(i18next.t("parentOrders.actionFailed")));
    error.mockRestore();
  });
});
