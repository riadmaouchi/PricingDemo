import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import i18next from "i18next";
import { SourcedMarketsView } from "./SourcedMarketsView";

describe("the markets of the cockpit", () => {
  beforeEach(() =>
    vi.stubGlobal(
      "fetch",
      vi.fn(async () => new Response(null, { status: 404 })),
    ),
  );
  afterEach(() => vi.unstubAllGlobals());

  it("lists the sources of listings, volatility and rates under the venues of the underlying", () => {
    render(
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <SourcedMarketsView underlyingSymbol="ETH" />
      </QueryClientProvider>,
    );

    expect(screen.getByRole("region", { name: i18next.t("markets.spotIndex") })).toHaveTextContent("ETH");
    const sources = screen.getByRole("region", { name: i18next.t("providers.title") });
    expect(
      Array.from(sources.querySelectorAll("section.provider-section")).map((section) =>
        section.getAttribute("aria-label"),
      ),
    ).toEqual(["listings", "volatility", "rates"].map((section) => i18next.t(`providers.sections.${section}.title`)));
  });
});
