import { type QuoteRequestClient, QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import { quoteStream } from "@pricing/desk-kit/quotes/quoteStreams.testkit";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import { page } from "vitest/browser";
import { deskParentOrderOf } from "../apps/cockpit/src/quotes/deskParentOrderMessages.testkit";
import { RequestsView } from "../apps/cockpit/src/quotes/RequestsView";

const height = 900;

function requestsShownIn(width: number) {
  const client = {
    watchBlotter: (onViews: (views: ReturnType<typeof quoteStream>[]) => void) => {
      onViews(["first", "second", "third"].map((RequestId) => quoteStream({ RequestId })));
      return () => {};
    },
    describeDesk: async () => null,
    describeAutoPricingRules: async () => ({ Rules: [], ClientTiers: [] }),
    describeDeskParentOrders: async () => [deskParentOrderOf()],
  } as unknown as QuoteRequestClient;
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <QuoteRequestClientContext.Provider value={client}>
        <div className="terminal" style={{ width, height }}>
          <main className="terminal-main terminal-main--full">
            <RequestsView isBelowTheRiskStrip />
          </main>
        </div>
      </QuoteRequestClientContext.Provider>
    </QueryClientProvider>,
  );
}

describe("the requests page in a real browser", () => {
  beforeEach(() => {
    vi.stubGlobal("fetch", async () => Response.json([]));
  });
  afterEach(() => vi.unstubAllGlobals());

  it.each([1024, 1440, 1920])("stacks its parts over the whole width without cutting any at %i px", async (width) => {
    await page.viewport(width, height);
    requestsShownIn(width);
    await screen.findAllByRole("row");
    await screen.findByRole("region", { name: "Client orders over time" });
    expect(await document.fonts.load('13px "JetBrains Mono Variable"')).not.toHaveLength(0);

    const view = document.querySelector<HTMLElement>(".requests-view") as HTMLElement;
    const parts = [...view.children].map((part) => part.getBoundingClientRect());

    expect(parts).toHaveLength(5);
    for (const [index, part] of parts.entries()) {
      expect(part.width).toBeGreaterThan(width * 0.9);
      expect(part.right).toBeLessThanOrEqual(width);
      expect(part.top).toBeGreaterThanOrEqual(parts[index - 1]?.bottom ?? 0);
    }
    expect(view.scrollWidth).toBeLessThanOrEqual(view.clientWidth);
  });
});
