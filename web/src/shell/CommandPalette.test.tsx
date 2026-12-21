import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, within } from "@testing-library/react";
import i18next from "i18next";
import type { ReactNode } from "react";
import { formattersFor } from "../i18n/deskLanguage";
import { CommandPalette } from "./CommandPalette";

const withQueries = (palette: ReactNode) => (
  <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
    {palette}
  </QueryClientProvider>
);

const optionTexts = (palette: HTMLElement) =>
  within(palette)
    .getAllByRole("option")
    .map((option) => option.textContent);

describe("command palette", () => {
  it("lists only the views the trader may open with their shortcuts, goes to the chosen one and closes", () => {
    const onViewChange = vi.fn();
    const onOpenChange = vi.fn();
    const { rerender } = render(
      withQueries(
        <CommandPalette
          isOpen
          onOpenChange={onOpenChange}
          availableViews={["chain", "markets"]}
          onViewChange={onViewChange}
        />,
      ),
    );
    const palette = screen.getByRole("dialog", { name: i18next.t("palette.title") });
    expect(optionTexts(palette)).toEqual([
      `${i18next.t("topBar.chainView")}G C`,
      `${i18next.t("topBar.marketsView")}G M`,
    ]);

    fireEvent.click(within(palette).getByRole("option", { name: new RegExp(`^${i18next.t("topBar.marketsView")}`) }));
    expect(onViewChange).toHaveBeenCalledWith("markets");
    expect(onOpenChange).toHaveBeenCalledWith(false);

    rerender(
      withQueries(
        <CommandPalette
          isOpen
          onOpenChange={onOpenChange}
          availableViews={["chain", "positions"]}
          onViewChange={onViewChange}
        />,
      ),
    );
    expect(
      screen.getByRole("option", { name: new RegExp(`^${i18next.t("topBar.positionsView")}`) }),
    ).toBeInTheDocument();
  });

  it("opens a favourite chain or an underlying on the chain view, and runs the actions", async () => {
    const onViewChange = vi.fn();
    const onChainChange = vi.fn();
    const onShowShortcuts = vi.fn();
    const onSignOut = vi.fn();
    const readUnderlyings = vi.fn(async () => ["BTC", "ETH"]);
    render(
      withQueries(
        <CommandPalette
          isOpen
          onOpenChange={vi.fn()}
          availableViews={["chain"]}
          onViewChange={onViewChange}
          favourites={[{ underlyingSymbol: "BTC", expiryDate: "2026-12-25" }]}
          onChainChange={onChainChange}
          onShowShortcuts={onShowShortcuts}
          onSignOut={onSignOut}
          readUnderlyings={readUnderlyings}
        />,
      ),
    );
    const palette = screen.getByRole("dialog", { name: i18next.t("palette.title") });
    const christmas = `BTC ${formattersFor("fr").expiry.format(new Date("2026-12-25T00:00:00Z"))}`;

    fireEvent.click(within(palette).getByRole("option", { name: christmas }));
    expect(onChainChange).toHaveBeenCalledWith({ underlyingSymbol: "BTC", expiryDate: "2026-12-25" });
    expect(onViewChange).toHaveBeenCalledWith("chain");

    fireEvent.click(await within(palette).findByRole("option", { name: "ETH" }));
    expect(onChainChange).toHaveBeenLastCalledWith({ underlyingSymbol: "ETH", expiryDate: "" });

    fireEvent.click(
      within(palette).getByRole("option", { name: new RegExp(`^${i18next.t("palette.showShortcuts")}`) }),
    );
    expect(onShowShortcuts).toHaveBeenCalledOnce();
    fireEvent.click(within(palette).getByRole("option", { name: i18next.t("palette.signOut") }));
    expect(onSignOut).toHaveBeenCalledOnce();
    expect(readUnderlyings).toHaveBeenCalledOnce();
  });

  it("reads no underlying when it cannot open a chain, and follows the language of the desk", async () => {
    const readUnderlyings = vi.fn(async () => ["BTC"]);
    const props = { onOpenChange: vi.fn(), availableViews: ["chain"] as const, onViewChange: vi.fn(), readUnderlyings };
    const { rerender } = render(withQueries(<CommandPalette isOpen {...props} />));
    const language = i18next.language;

    await i18next.changeLanguage(language === "en" ? "fr" : "en");
    rerender(withQueries(<CommandPalette isOpen {...props} />));
    expect(screen.getByRole("dialog", { name: i18next.t("palette.title") })).toBeInTheDocument();
    await i18next.changeLanguage(language);

    rerender(withQueries(<CommandPalette isOpen={false} {...props} />));
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(readUnderlyings).not.toHaveBeenCalled();
  });

  it("opens an expiry of the underlying on screen that still trades, on the chain view", async () => {
    const onViewChange = vi.fn();
    const onChainChange = vi.fn();
    render(
      withQueries(
        <CommandPalette
          isOpen
          onOpenChange={vi.fn()}
          availableViews={["chain"]}
          onViewChange={onViewChange}
          onChainChange={onChainChange}
          readUnderlyings={async () => []}
          underlyingSymbol="ETH"
          readExpiries={async () => ["2026-11-27", "2026-12-25"]}
        />,
      ),
    );
    const palette = screen.getByRole("dialog", { name: i18next.t("palette.title") });
    const christmas = `ETH ${formattersFor("fr").expiry.format(new Date("2026-12-25T00:00:00Z"))}`;

    expect(await within(palette).findByText(i18next.t("palette.expiries", { underlying: "ETH" }))).toBeInTheDocument();
    expect(
      within(palette).queryByRole("option", {
        name: `ETH ${formattersFor("fr").expiry.format(new Date("2026-11-27T00:00:00Z"))}`,
      }),
    ).toBeNull();
    fireEvent.click(within(palette).getByRole("option", { name: christmas }));

    expect(onChainChange).toHaveBeenCalledWith({ underlyingSymbol: "ETH", expiryDate: "2026-12-25" });
    expect(onViewChange).toHaveBeenCalledWith("chain");
  });
});
