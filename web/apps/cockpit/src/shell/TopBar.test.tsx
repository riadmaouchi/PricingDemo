import { antiForgeryHeaders } from "@pricing/desk-kit/gateway/gatewayRequests";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import i18next from "i18next";
import { TopBar } from "./TopBar";

await import("@pricing/desk-kit/shell/AccountPopover");

type TopBarProps = Parameters<typeof TopBar>[0];

function topBar(props: Partial<TopBarProps> = {}) {
  const handlers = { onThemeChange: vi.fn() };
  render(
    <TopBar
      traderName="Ada Lovelace"
      themePreference="system"
      instrumentPicker={<span data-testid="picker" />}
      {...handlers}
      {...props}
    />,
  );
  return handlers;
}

const account = (name: string) => screen.getByRole("button", { name: i18next.t("topBar.account", { name }) });

describe("top bar", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("names the desk and holds the instrument picker, the stream state being told once in the status bar", () => {
    topBar();

    expect(screen.getByText(i18next.t("brand"))).toHaveClass("brand-name");
    expect(document.querySelector(".brand-mark")).toHaveAttribute("aria-hidden", "true");
    expect(document.querySelector(".top-bar-instrument")).toContainElement(screen.getByTestId("picker"));
    expect(document.querySelector(".status-pill")).toBeNull();
    expect(screen.queryByRole("radiogroup", { name: i18next.t("topBar.views") })).toBeNull();
  });

  it("gathers the language, the theme and the sign-out in the account of the trader, named with its initials", async () => {
    topBar({ traderName: "ada byron lovelace" });

    expect(account("ada byron lovelace")).toHaveTextContent(/^ada byron lovelace$/);
    expect(account("ada byron lovelace").querySelector(".account-avatar")).toHaveAttribute("data-initials", "AB");
    fireEvent.click(account("ada byron lovelace"));

    expect(await screen.findByText(i18next.t("topBar.language"))).toBeInTheDocument();
    expect(screen.getByText(i18next.t("topBar.theme"))).toBeInTheDocument();
    expect(screen.getByRole("button", { name: i18next.t("topBar.signOut") })).toBeInTheDocument();
  });

  it("signs the trader out through the gateway with the anti-forgery header", async () => {
    const fetch = vi.fn(
      async (_path: string, _init?: RequestInit) => ({ type: "opaqueredirect", url: "" }) as Response,
    );
    vi.stubGlobal("fetch", fetch);
    topBar();

    fireEvent.click(account("Ada Lovelace"));
    fireEvent.click(await screen.findByRole("button", { name: i18next.t("topBar.signOut") }));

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
