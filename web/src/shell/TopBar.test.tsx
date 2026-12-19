import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { antiForgeryHeaders } from "../gateway/gatewayRequests";
import { allDeskViews, type DeskView, TopBar, traderOnlyViews } from "./TopBar";

type TopBarProps = Parameters<typeof TopBar>[0];

function topBar(props: Partial<TopBarProps> = {}) {
  const handlers = { onViewChange: vi.fn(), onThemeChange: vi.fn() };
  render(
    <TopBar
      traderName="Ada Lovelace"
      status="streaming"
      view="chain"
      themePreference="system"
      instrumentPicker={<span data-testid="picker" />}
      {...handlers}
      {...props}
    />,
  );
  return handlers;
}

const viewTabs = () => within(screen.getByRole("radiogroup", { name: i18next.t("topBar.views") }));

describe("top bar", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("names the desk, holds the instrument picker and shows the stream state", () => {
    topBar({ status: "reconnecting" });

    expect(screen.getByText(i18next.t("brand"))).toHaveClass("brand-name");
    expect(document.querySelector(".brand-mark")).toHaveAttribute("aria-hidden", "true");
    expect(document.querySelector(".top-bar-instrument")).toContainElement(screen.getByTestId("picker"));
    const status = screen.getByText(i18next.t("stream.reconnecting"));
    expect(status).toHaveClass("status-pill", "status-pill--reconnecting");
    expect(status.querySelector(".status-dot")).toHaveAttribute("aria-hidden", "true");
  });

  it("shows the trader by name and initials, at most two", () => {
    topBar({ traderName: "ada byron lovelace" });

    expect(screen.getByText("ada byron lovelace")).toHaveClass("trader-name");
    expect(document.querySelector(".trader-avatar")).toHaveTextContent("AB");
    expect(document.querySelector(".trader-avatar")).toHaveAttribute("aria-hidden", "true");
  });

  it("shows a T for a trader without a name", () => {
    topBar({ traderName: "" });

    expect(document.querySelector(".trader-avatar")).toHaveTextContent("T");
  });

  it("offers every view by default, in the desk's order, and switches to the one picked", () => {
    const { onViewChange } = topBar();

    expect(
      viewTabs()
        .getAllByRole("radio")
        .map((tab) => tab.textContent),
    ).toEqual(
      [
        "chainView",
        "workspacesView",
        "quoteRequestsView",
        "positionsView",
        "sheetsView",
        "parametersView",
        "marketsView",
        "referentialView",
      ].map((label) => i18next.t(`topBar.${label}`)),
    );
    expect(viewTabs().getByRole("radio", { name: i18next.t("topBar.chainView") })).toHaveAttribute(
      "aria-checked",
      "true",
    );

    fireEvent.click(viewTabs().getByRole("radio", { name: i18next.t("topBar.marketsView") }));
    expect(onViewChange).toHaveBeenCalledWith("markets");

    fireEvent.click(viewTabs().getByRole("radio", { name: i18next.t("topBar.chainView") }));
    expect(onViewChange).toHaveBeenCalledTimes(1);
  });

  it("offers only the views of the trader's roles", () => {
    const clientViews: DeskView[] = allDeskViews.filter((view) => !traderOnlyViews.includes(view));
    topBar({ availableViews: clientViews });

    expect(
      viewTabs()
        .getAllByRole("radio")
        .map((tab) => tab.textContent),
    ).toEqual(["chainView", "marketsView", "referentialView"].map((label) => i18next.t(`topBar.${label}`)));
    expect(traderOnlyViews).toEqual(["workspaces", "quoteRequests", "positions", "sheets", "parameters"]);
  });

  it("signs the trader out through the gateway with the anti-forgery header", async () => {
    const fetch = vi.fn(
      async (_path: string, _init?: RequestInit) => ({ type: "opaqueredirect", url: "" }) as Response,
    );
    vi.stubGlobal("fetch", fetch);
    topBar();

    fireEvent.click(screen.getByRole("button", { name: i18next.t("topBar.signOut") }));

    await waitFor(() => expect(fetch).toHaveBeenCalledOnce());
    expect(fetch.mock.calls[0]?.[0]).toBe("/bff/logout");
    expect(fetch.mock.calls[0]?.[1]).toEqual({
      method: "POST",
      headers: antiForgeryHeaders,
      credentials: "same-origin",
      redirect: "manual",
    });
  });
});
