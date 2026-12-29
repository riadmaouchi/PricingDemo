import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import type { ParentOrderMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { ClientParentOrders } from "./ClientParentOrders";
import { parentOrderOf } from "./parentOrderMessages.testkit";

function renderOrders(describeParentOrders: () => Promise<ParentOrderMessage[]>, stopOwnParentOrder = vi.fn()) {
  const client = {
    describeParentOrders: vi.fn(describeParentOrders),
    stopOwnParentOrder,
  } as unknown as QuoteRequestClient;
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

  const buttonNamed = (key: string) => screen.findByRole("button", { name: i18next.t(`client.parentOrders.${key}`) });

  it("stops an order only once the client confirms it", async () => {
    let order = parentOrderOf({ Actions: ["Stop"] });
    const stop = vi.fn(async () => {
      order = parentOrderOf({ State: "Stopped" });
      return order;
    });
    renderOrders(async () => [order], stop);

    fireEvent.click(await buttonNamed("stop"));
    fireEvent.click(await buttonNamed("keepWorking"));
    fireEvent.click(await buttonNamed("stop"));
    expect(stop).not.toHaveBeenCalled();
    fireEvent.click(await buttonNamed("confirmStop"));

    expect(await buttonNamed("confirmStop")).toBeDisabled();
    expect(await screen.findByText(i18next.t("client.parentOrders.state.Stopped"))).toBeInTheDocument();
    expect(screen.queryByRole("button")).toBeNull();
    expect(stop.mock.calls).toEqual([["order-1"]]);
  });

  it("says when the stop could not be sent and lets the client try again", async () => {
    renderOrders(async () => [parentOrderOf({ Actions: ["Stop"] })], vi.fn().mockRejectedValue(new Error("offline")));

    fireEvent.click(await buttonNamed("stop"));
    fireEvent.click(await buttonNamed("confirmStop"));

    expect(await screen.findByRole("alert")).toHaveTextContent(i18next.t("client.parentOrders.stopFailed"));
    expect(await buttonNamed("stop")).toBeEnabled();
  });

  it("shows nothing while the client has no order", async () => {
    const client = renderOrders(async () => []);

    await waitFor(() => expect(client.describeParentOrders).toHaveBeenCalled());
    expect(screen.queryByRole("region")).toBeNull();
  });
});
