import { act, fireEvent, render, screen, waitFor } from "@testing-library/react";
import i18next from "i18next";
import { describe, expect, it, vi } from "vitest";
import { AccountMenu, initialsOf } from "./AccountMenu";

await import("./AccountPopover");

const accountButton = (name: string) =>
  screen.getByRole("button", { name: i18next.t("client.account.open", { name }) });

describe("account of a client", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("shows the initials of the client, two at most, and a mark when the name is empty", () => {
    expect(initialsOf("Option Client")).toBe("OC");
    expect(initialsOf("ada byron lovelace")).toBe("AB");
    expect(initialsOf("")).toBe("?");
  });

  it("names the client on its button and follows a new name", () => {
    const { rerender } = render(
      <AccountMenu
        displayName="Option Client"
        label={i18next.t("client.account.open", { name: "Option Client" })}
        preference="system"
        setPreference={vi.fn()}
      />,
    );

    expect(accountButton("Option Client")).toHaveTextContent(/^Option Client$/);
    expect(document.querySelector(".account-avatar")).toHaveAttribute("aria-hidden", "true");
    expect(document.querySelector(".account-avatar")).toHaveAttribute("data-initials", "OC");

    rerender(
      <AccountMenu
        displayName="Ada Byron"
        label={i18next.t("client.account.open", { name: "Ada Byron" })}
        preference="system"
        setPreference={vi.fn()}
      />,
    );

    expect(accountButton("Ada Byron")).toHaveTextContent(/^Ada Byron$/);
    expect(document.querySelector(".account-avatar")).toHaveAttribute("data-initials", "AB");
  });

  it("opens on the language, the theme and the sign-out of the client, in the language chosen", async () => {
    const setPreference = vi.fn();
    const { rerender } = render(
      <AccountMenu
        displayName="Option Client"
        label={i18next.t("client.account.open", { name: "Option Client" })}
        preference="system"
        setPreference={setPreference}
      />,
    );

    fireEvent.click(accountButton("Option Client"));

    expect(await screen.findByText("Option Client", { selector: ".account-heading" })).toBeInTheDocument();
    expect(screen.getByText(i18next.t("topBar.language"))).toBeInTheDocument();
    fireEvent.click(screen.getByRole("radio", { name: i18next.t("themes.night") }));
    expect(setPreference).toHaveBeenCalledWith("night");

    rerender(
      <AccountMenu
        displayName="Option Client"
        label={i18next.t("client.account.open", { name: "Option Client" })}
        preference="night"
        setPreference={setPreference}
      />,
    );
    expect(screen.getByRole("radio", { name: i18next.t("themes.night") })).toHaveAttribute("data-state", "on");

    await act(async () => {
      await i18next.changeLanguage("en");
    });
    expect(screen.getByText(i18next.t("topBar.theme"))).toHaveTextContent("Theme");
    expect(screen.getByRole("button", { name: i18next.t("topBar.signOut") })).toBeInTheDocument();
  });

  it("signs the client out through the gateway", async () => {
    const fetch = vi.fn(
      async (_path: string, _init?: RequestInit) => ({ type: "opaqueredirect", url: "" }) as Response,
    );
    vi.stubGlobal("fetch", fetch);
    render(
      <AccountMenu
        displayName="Option Client"
        label={i18next.t("client.account.open", { name: "Option Client" })}
        preference="system"
        setPreference={vi.fn()}
      />,
    );

    fireEvent.click(accountButton("Option Client"));
    fireEvent.click(await screen.findByRole("button", { name: i18next.t("topBar.signOut") }));

    await waitFor(() => expect(fetch).toHaveBeenCalledOnce());
    expect(fetch.mock.calls[0]?.[0]).toBe("/bff/logout");
  });

  it("loads its menu only once opened, warmed by a pointer or the keyboard, and closes and opens again from the same button", async () => {
    render(
      <AccountMenu
        displayName="Option Client"
        label={i18next.t("client.account.open", { name: "Option Client" })}
        preference="system"
        setPreference={vi.fn()}
      />,
    );

    fireEvent.pointerEnter(accountButton("Option Client"));
    fireEvent.focus(accountButton("Option Client"));
    expect(screen.queryByRole("dialog")).toBeNull();

    fireEvent.click(accountButton("Option Client"));
    expect(await screen.findByRole("dialog")).toBeInTheDocument();
    fireEvent.click(accountButton("Option Client"));
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    fireEvent.click(accountButton("Option Client"));
    expect(await screen.findByRole("dialog")).toBeInTheDocument();
  });
});
