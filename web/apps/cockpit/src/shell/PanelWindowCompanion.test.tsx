import { QuoteRequestClientContext } from "@pricing/desk-kit/quotes/quoteRequestClient";
import { act, render, waitFor } from "@testing-library/react";
import i18next from "i18next";
import { Router } from "wouter";
import { memoryLocation } from "wouter/memory-location";
import { PanelWindowCompanion } from "./PanelWindowCompanion";

function companion(path: string, reportsPresence: boolean) {
  const reportPresence = vi.fn(async () => {});
  const location = memoryLocation({ path });
  render(
    <QuoteRequestClientContext.Provider value={{ reportPresence } as never}>
      <Router hook={location.hook}>
        <PanelWindowCompanion reportsPresence={reportsPresence} />
      </Router>
    </QuoteRequestClientContext.Provider>,
  );
  return { reportPresence, location };
}

describe("companion of a panel window", () => {
  beforeEach(() => {
    document.title = "Pricing Desk";
  });

  it("tells the desk that its trader is there, as the main window does", async () => {
    const { reportPresence } = companion("/positions", true);

    await waitFor(() => expect(reportPresence).toHaveBeenCalledOnce());
  });

  it("reports nobody for a reader who makes no price", () => {
    expect(companion("/markets", false).reportPresence).not.toHaveBeenCalled();
  });

  it("names the window after its view, and after its chain as the trader changes it", () => {
    const { location } = companion("/positions", false);
    expect(document.title).toBe(`${i18next.t("deskViews.positions")} · ${i18next.t("brand")}`);

    act(() => location.navigate("/chain/ETH/2027-03-26"));
    expect(document.title).toBe(`ETH · 2027-03-26 · ${i18next.t("deskViews.chain")} · ${i18next.t("brand")}`);
  });

  it("names the window of one widget after the widget", () => {
    companion("/widget/desk/smile/blue", false);

    expect(document.title).toBe(`${i18next.t("workspaces.widgets.smile")} · ${i18next.t("brand")}`);
  });

  it("leaves the title of the page alone at an address that is no view", () => {
    companion("/", false);

    expect(document.title).toBe("Pricing Desk");
  });
});
