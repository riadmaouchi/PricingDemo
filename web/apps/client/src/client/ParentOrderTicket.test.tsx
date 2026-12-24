import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import type { QuotedOptionRequest } from "@pricing/desk-kit/quotes/quoteStreams";
import { QuoteTicketsProvider, useQuoteTickets } from "@pricing/desk-kit/quotes/quoteTickets";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import i18next from "i18next";
import { useEffect } from "react";
import { ParentOrderTicket } from "./ParentOrderTicket";
import { parentOrderOf } from "./parentOrderMessages.testkit";

const unaskedOption: QuotedOptionRequest = {
  optionId: "call-1",
  underlyingSymbol: "BTC",
  expiryDate: "2026-12-25",
  strike: 60_000,
  right: "Call",
};

const option: QuotedOptionRequest = { ...unaskedOption, asked: { side: "Sell", contracts: 3 } };

function TicketOpenedOn({ opened }: Readonly<{ opened: QuotedOptionRequest | null }>) {
  const { open } = useQuoteTickets();
  useEffect(() => {
    if (opened) {
      open(opened);
    }
  }, [open, opened]);
  return <ParentOrderTicket />;
}

function renderTicket(opened: QuotedOptionRequest | null = option) {
  const client = {
    cancel: vi.fn(async () => {}),
    startParentOrder: vi.fn(async () => parentOrderOf()),
  } as unknown as QuoteRequestClient;
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <QuoteRequestClientContext.Provider value={client}>
        <QuoteTicketsProvider>
          <TicketOpenedOn opened={opened} />
        </QuoteTicketsProvider>
      </QuoteRequestClientContext.Provider>
    </QueryClientProvider>,
  );
  return client;
}

const field = (key: string) => screen.getByLabelText(i18next.t(key));

const start = () => fireEvent.click(screen.getByRole("button", { name: i18next.t("client.parentOrders.start") }));

describe("ParentOrderTicket", () => {
  it("shows nothing until a ticket is open", () => {
    renderTicket(null);

    expect(screen.queryByRole("region")).toBeNull();
  });

  it("starts the order on the side and quantity the client asked, worked in steps of its precision", async () => {
    const client = renderTicket();
    await screen.findByRole("region", { name: i18next.t("client.parentOrders.title") });
    expect(screen.getByRole("button", { name: i18next.t("client.parentOrders.sell") })).toHaveAttribute(
      "aria-pressed",
      "true",
    );
    expect(field("client.parentOrders.quantity")).toHaveValue("3");

    fireEvent.change(field("client.parentOrders.quantity"), { target: { value: "2.5" } });
    fireEvent.change(field("client.parentOrders.duration"), { target: { value: "90" } });
    fireEvent.change(field("client.parentOrders.limit"), { target: { value: "1250.5" } });
    start();

    await waitFor(() =>
      expect(client.startParentOrder).toHaveBeenCalledWith(option, "Sell", "2.5", "0.1", 90, "1250.5"),
    );
    expect(await screen.findByText(i18next.t("client.parentOrders.started", { minutes: 90 }))).toBeInTheDocument();
  });

  it("offers to buy one contract when the client asked for nothing in particular, and says nothing before a start", async () => {
    const client = renderTicket(unaskedOption);
    await screen.findByRole("region", { name: i18next.t("client.parentOrders.title") });

    expect(screen.getByRole("button", { name: i18next.t("client.parentOrders.buy") })).toHaveAttribute(
      "aria-pressed",
      "true",
    );
    expect(screen.getByRole("button", { name: i18next.t("client.parentOrders.sell") })).toHaveAttribute(
      "aria-pressed",
      "false",
    );
    expect(field("client.parentOrders.quantity")).toHaveValue("1");
    expect(screen.queryByRole("status")).toBeNull();
    fireEvent.change(field("client.parentOrders.limit"), { target: { value: "   " } });
    start();

    await waitFor(() => expect(client.startParentOrder).toHaveBeenCalledWith(unaskedOption, "Buy", "1", "1", 60, null));
  });

  it("buys over an hour without a limit unless told otherwise", async () => {
    const client = renderTicket();
    await screen.findByRole("region", { name: i18next.t("client.parentOrders.title") });

    fireEvent.click(screen.getByRole("button", { name: i18next.t("client.parentOrders.buy") }));
    start();

    await waitFor(() => expect(client.startParentOrder).toHaveBeenCalledWith(option, "Buy", "3", "1", 60, null));
    expect(screen.getByRole("button", { name: i18next.t("client.parentOrders.buy") })).toHaveAttribute(
      "aria-pressed",
      "true",
    );
  });

  it("refuses terms it cannot read without calling the desk", async () => {
    const client = renderTicket();
    await screen.findByRole("region", { name: i18next.t("client.parentOrders.title") });

    fireEvent.change(field("client.parentOrders.duration"), { target: { value: "0" } });
    start();
    expect(await screen.findByText(i18next.t("client.parentOrders.invalid"))).toBeInTheDocument();
    fireEvent.change(field("client.parentOrders.duration"), { target: { value: "60" } });
    fireEvent.change(field("client.parentOrders.quantity"), { target: { value: "abc" } });
    start();
    fireEvent.change(field("client.parentOrders.quantity"), { target: { value: "1" } });
    fireEvent.change(field("client.parentOrders.limit"), { target: { value: "abc" } });
    start();

    expect(client.startParentOrder).not.toHaveBeenCalled();
  });

  it("tells why the desk refused the order, and when it could not be reached", async () => {
    const client = renderTicket();
    vi.mocked(client.startParentOrder).mockResolvedValueOnce(
      parentOrderOf({ State: "Refused", Refusal: "DeadlinePassed" }),
    );
    await screen.findByRole("region", { name: i18next.t("client.parentOrders.title") });

    start();
    expect(
      await screen.findByText(i18next.t("client.parentOrders.refused", { reason: "DeadlinePassed" })),
    ).toBeInTheDocument();
    vi.mocked(client.startParentOrder).mockRejectedValueOnce(new Error("hub down"));
    start();

    expect(await screen.findByText(i18next.t("client.parentOrders.failed"))).toBeInTheDocument();
  });
});
