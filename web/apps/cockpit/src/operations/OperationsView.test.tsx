import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, fireEvent, render, screen } from "@testing-library/react";
import i18next from "i18next";
import { OperationsView } from "./OperationsView";

vi.mock("./SettingsHistory", () => ({
  SettingsHistory: ({ underlyingSymbol }: { underlyingSymbol: string }) => <p>{`changes of ${underlyingSymbol}`}</p>,
}));
vi.mock("../quotes/AutoPricingRulesEditor", () => ({ AutoPricingRulesEditor: () => <p>rules</p> }));
vi.mock("../tokens/TokenLedgerView", () => ({ TokenLedgerView: () => <p>ledger</p> }));
vi.mock("../instruments/InstrumentsBrowser", () => ({ InstrumentsBrowser: () => <p>contracts</p> }));
vi.mock("../markets/SourcedMarketsView", () => ({
  SourcedMarketsView: ({ underlyingSymbol }: { underlyingSymbol: string }) => <p>{`sources of ${underlyingSymbol}`}</p>,
}));

const open = (title: string) => fireEvent.click(screen.getByRole("radio", { name: title }));

describe("operations of the desk", () => {
  it("opens on the past settings, then shows each page that is chosen", async () => {
    render(
      <QueryClientProvider client={new QueryClient()}>
        <OperationsView underlyingSymbol="ETH" />
      </QueryClientProvider>,
    );

    expect(screen.getByRole("radiogroup", { name: i18next.t("operations.pages") })).toBeInTheDocument();
    expect(screen.getByText("changes of ETH")).toBeInTheDocument();
    for (const [title, shown] of [
      [i18next.t("operations.rules"), "rules"],
      [i18next.t("deskViews.tokens"), "ledger"],
      [i18next.t("deskViews.instruments"), "contracts"],
      [i18next.t("operations.sources"), "sources of ETH"],
    ] as const) {
      open(title);
      expect(await screen.findByText(shown)).toBeInTheDocument();
    }
    open(i18next.t("operations.sources"));
    expect(screen.getByText("sources of ETH")).toBeInTheDocument();
    await act(() => i18next.changeLanguage("en"));
    expect(screen.getByRole("radio", { name: "Referential" })).toBeInTheDocument();
    await act(() => i18next.changeLanguage("fr"));
  });
});
