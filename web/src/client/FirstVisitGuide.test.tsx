import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import i18next from "i18next";
import { FirstVisitGuide } from "./FirstVisitGuide";
import { firstVisitGuide, nextStepOf, type SeenGuidesGateway } from "./firstVisit";

function guideWith(read: SeenGuidesGateway["read"]) {
  const gateway = { read: vi.fn(read), markSeen: vi.fn(async () => {}) };
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <FirstVisitGuide gateway={gateway} />
    </QueryClientProvider>,
  );
  return gateway;
}

const guide = () => screen.findByRole("region", { name: i18next.t("client.guide.title") });

describe("first visit of a client", () => {
  it("walks through choosing an expiry, tapping a price and reading the ticket, then never shows again", async () => {
    const gateway = guideWith(async () => []);

    expect(await guide()).toHaveTextContent(i18next.t("client.guide.steps.expiry.title"));
    expect(screen.getByText(i18next.t("client.guide.progress", { step: 1, steps: 3 }))).toBeInTheDocument();

    fireEvent.click(screen.getByRole("button", { name: i18next.t("client.guide.next") }));
    expect(screen.getByText(i18next.t("client.guide.steps.price.text"))).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: i18next.t("client.guide.next") }));
    expect(screen.getByText(i18next.t("client.guide.steps.ticket.title"))).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: i18next.t("client.guide.skip") })).toBeNull();

    fireEvent.click(screen.getByRole("button", { name: i18next.t("client.guide.done") }));

    await waitFor(() => expect(screen.queryByRole("region", { name: i18next.t("client.guide.title") })).toBeNull());
    expect(gateway.markSeen).toHaveBeenCalledExactlyOnceWith(firstVisitGuide);
  });

  it("is skipped at once and kept skipped", async () => {
    const gateway = guideWith(async () => []);

    await guide();
    fireEvent.click(screen.getByRole("button", { name: i18next.t("client.guide.skip") }));

    await waitFor(() => expect(screen.queryByRole("region", { name: i18next.t("client.guide.title") })).toBeNull());
    expect(gateway.markSeen).toHaveBeenCalledExactlyOnceWith(firstVisitGuide);
  });

  it("stays hidden once seen, or when the gateway cannot say", async () => {
    const seen = guideWith(async () => [firstVisitGuide]);
    await waitFor(() => expect(seen.read).toHaveBeenCalled());
    expect(screen.queryByRole("region", { name: i18next.t("client.guide.title") })).toBeNull();

    const unknown = guideWith(async () => {
      throw new Error("gateway down");
    });
    await waitFor(() => expect(unknown.read).toHaveBeenCalled());
    expect(screen.queryByRole("region", { name: i18next.t("client.guide.title") })).toBeNull();
  });

  it("goes from one step to the next and ends after the ticket", () => {
    expect(nextStepOf("expiry")).toBe("price");
    expect(nextStepOf("price")).toBe("ticket");
    expect(nextStepOf("ticket")).toBeNull();
  });
});
