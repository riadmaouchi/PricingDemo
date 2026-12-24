import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import type { ParentOrderMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { ClientParentOrders } from "./ClientParentOrders";
import { parentOrderOf } from "./parentOrderMessages.testkit";

function renderOrders(describeParentOrders: () => Promise<ParentOrderMessage[]>) {
  const client = { describeParentOrders: vi.fn(describeParentOrders) } as unknown as QuoteRequestClient;
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <QuoteRequestClientContext.Provider value={client}>
        <ClientParentOrders />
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

describe("ClientParentOrders", () => {
  it("shows each of the client's orders with what is done, its average price and its state", async () => {
    renderOrders(async () => [
      parentOrderOf({ OrderId: "done", State: "Done", QuantityDone: "20", AveragePrice: "1250.5" }),
      parentOrderOf({ OrderId: "working", Side: "Sell", Right: "Put" }),
      parentOrderOf({ OrderId: "unknown", State: "Suspended" }),
    ]);

    const list = await screen.findByRole("region", { name: i18next.t("client.parentOrders.listTitle") });
    expect(
      within(list)
        .getAllByRole("listitem")
        .map((line) => line.dataset.orderId),
    ).toEqual(["working", "done", "unknown"]);
    const working = orderLine(list, "working");
    const done = orderLine(list, "done");
    expect(working.querySelector(".client-parent-order-terms")?.textContent).toMatch(
      new RegExp(`^${i18next.t("client.parentOrders.sell")} 20 BTC .+ Put$`),
    );
    expect(done.querySelector(".client-parent-order-terms")?.textContent).toMatch(
      new RegExp(`^${i18next.t("client.parentOrders.buy")} 20 BTC `),
    );
    expect(within(working).getByRole("meter")).toHaveAttribute("value", "0.25");
    expect(within(working).getByRole("meter")).toHaveAccessibleName(/^5 \/ 20 /);
    expect(working).toHaveTextContent(i18next.t("client.parentOrders.state.Working"));
    expect(working).not.toHaveTextContent(i18next.t("client.parentOrders.average", { price: "" }).trim());
    expect(done).toHaveTextContent(i18next.t("client.parentOrders.average", { price: "" }).trim());
    expect(done).toHaveTextContent(i18next.t("client.parentOrders.state.Done"));
    expect(orderLine(list, "unknown").querySelector(".client-parent-order-state")?.textContent).toBe("Suspended");
  });

  it("shows nothing while the client has no order", async () => {
    const client = renderOrders(async () => []);

    await waitFor(() => expect(client.describeParentOrders).toHaveBeenCalled());
    expect(screen.queryByRole("region")).toBeNull();
  });
});
