import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, fireEvent, render, screen } from "@testing-library/react";
import i18next from "i18next";
import { afterEach, beforeAll, describe, expect, it, vi } from "vitest";
import { ReviewView } from "./ReviewView";

function show(answerOf: (path: string) => Response) {
  vi.stubGlobal("fetch", async (path: string) => answerOf(path));
  const refused = () => Promise.reject(new Error("engine restarting"));
  const client = {
    describeDesk: refused,
    describeHedgeResult: refused,
    describeValueAtRisk: refused,
    describeAutoPricingRules: async () => ({ Rules: [], ClientTiers: [] }),
    describeDeskParentOrders: refused,
    describeHedgeOrders: refused,
    watchBlotter: () => () => {},
  } as unknown as QuoteRequestClient;
  const queries = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={queries}>
      <QuoteRequestClientContext.Provider value={client}>
        <ReviewView />
      </QuoteRequestClientContext.Provider>
    </QueryClientProvider>,
  );
  return { refresh: () => act(() => queries.invalidateQueries()) };
}

const open = (page: string) => fireEvent.click(screen.getByRole("radio", { name: i18next.t(`${page}.title`) }));
const nothing = () => Response.json([]);

describe("review of the desk", () => {
  beforeAll(async () => {
    await Promise.all([
      import("../analysis/DayReport"),
      import("../analysis/ClientProfitability"),
      import("../analysis/RequestPivot"),
      import("./RulesReview"),
    ]);
  });
  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it("goes from taking over to the handover, page by page", async () => {
    show(nothing);

    expect(screen.getAllByRole("radio").map((page) => page.textContent)).toEqual(
      ["takingOver", "dayReport", "clientProfits", "requestAnalysis", "rulesReview", "handover"].map((page) =>
        i18next.t(`${page}.title`),
      ),
    );
    expect(await screen.findByText(i18next.t("takingOver.unavailable"))).toBeInTheDocument();
    open("dayReport");
    expect(await screen.findByText(i18next.t("dayReport.unavailable"))).toBeInTheDocument();
    open("clientProfits");
    expect(await screen.findByText(i18next.t("clientProfits.period"))).toBeInTheDocument();
    open("handover");
    expect(await screen.findByLabelText(i18next.t("handover.text"))).toBeInTheDocument();
  });

  it("stays on a page clicked twice", async () => {
    show(nothing);
    open("handover");
    open("handover");

    expect(screen.getByRole("radio", { name: i18next.t("handover.title") })).toBeChecked();
    expect(screen.getByLabelText(i18next.t("handover.text"))).toBeInTheDocument();
  });

  it("compares and studies the pricing rules of the underlyings that have parameters", async () => {
    let parameters: Response = nothing();
    const { refresh } = show((path) => (path.startsWith("/api/pricing-parameters") ? parameters.clone() : nothing()));
    open("rulesReview");
    expect(await screen.findByText(i18next.t("rulesReview.noUnderlying"))).toBeInTheDocument();

    parameters = Response.json([{ underlyingSymbol: "BTC" }]);
    await refresh();
    const comparison = await screen.findByRole("region", { name: i18next.t("quotingRulesComparison.title") });
    expect(comparison).toBeInTheDocument();
    expect(screen.getByRole("region", { name: i18next.t("quotingRulesStudy.title") })).toBeInTheDocument();
  });

  it("says when the underlyings do not answer", async () => {
    show(() => new Response(null, { status: 502 }));
    open("rulesReview");

    expect(await screen.findByText(i18next.t("rulesReview.unavailable"))).toBeInTheDocument();
  });
});
