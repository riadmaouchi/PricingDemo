import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor } from "@testing-library/react";
import { ExpiryEvents } from "./ExpiryEvents";

const trading = ["2026-12-04", "2026-12-25", "2027-01-29"];
const event = (kind: string, scheduledAt: string) => ({ kind, scheduledAt, source: "federal-reserve" });

describe("events marked on the expiries", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("names each event on the first expiry that prices it", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn(
        async () =>
          new Response(
            JSON.stringify({
              events: [
                event("Employment", "2026-12-04T07:59:59Z"),
                event("Inflation", "2026-12-04T08:00:00Z"),
                event("CentralBankDecision", "2026-12-09T19:00:00Z"),
                event("ConsumerSpending", "2027-02-26T13:30:00Z"),
              ],
              unavailableKinds: [],
            }),
          ),
      ),
    );
    render(
      <QueryClientProvider client={new QueryClient()}>
        <ExpiryEvents underlyingSymbol="BTC">
          {(noteOf) => (
            <ul>
              {trading.map((expiry) => (
                <li key={expiry}>{noteOf(expiry, trading)}</li>
              ))}
            </ul>
          )}
        </ExpiryEvents>
      </QueryClientProvider>,
    );

    await waitFor(() =>
      expect(screen.getAllByRole("listitem").map((note) => note.textContent)).toEqual([
        "Emploi américain",
        "Inflation américaine · Décision de la Fed",
        "",
      ]),
    );
  });
});
