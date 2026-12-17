// @vitest-environment jsdom
import { act, cleanup, fireEvent, render, renderHook, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { deskThemeStorageKey, isDarkDeskTheme, resolveDeskTheme, useDeskTheme } from "./deskTheme";
import { ThemeSwitcher } from "./ThemeSwitcher";

function DeskWithSwitcher() {
  const { preference, setPreference } = useDeskTheme();
  return <ThemeSwitcher preference={preference} onChange={setPreference} />;
}

describe("desk theme", () => {
  beforeEach(() => window.localStorage.clear());
  afterEach(() => {
    cleanup();
    delete document.documentElement.dataset.theme;
  });

  it("follows the operating system only when the trader asked for it", () => {
    expect(resolveDeskTheme("system", true)).toBe("terminal");
    expect(resolveDeskTheme("system", false)).toBe("day");
    expect(resolveDeskTheme("night", false)).toBe("night");
  });

  it("treats every theme but the day theme as dark", () => {
    expect(isDarkDeskTheme("terminal")).toBe(true);
    expect(isDarkDeskTheme("night")).toBe(true);
    expect(isDarkDeskTheme("day")).toBe(false);
  });

  it("starts on the terminal theme and paints the document with it", () => {
    const { result } = renderHook(() => useDeskTheme());

    expect(result.current.theme).toBe("terminal");
    expect(document.documentElement.dataset.theme).toBe("terminal");
    expect(document.documentElement.style.colorScheme).toBe("dark");
  });

  it("starts on the default of the page when nothing was chosen, and when the browser refuses its storage", () => {
    window.localStorage.removeItem(deskThemeStorageKey);
    expect(renderHook(() => useDeskTheme("day")).result.current.theme).toBe("day");

    const refuse = vi.spyOn(Storage.prototype, "getItem").mockImplementation(() => {
      throw new Error("storage disabled");
    });
    expect(renderHook(() => useDeskTheme("day")).result.current.preference).toBe("day");
    expect(renderHook(() => useDeskTheme()).result.current.preference).toBe("terminal");
    refuse.mockRestore();
  });

  it("remembers the chosen theme for the next visit", () => {
    const { result, unmount } = renderHook(() => useDeskTheme());
    act(() => result.current.setPreference("day"));
    unmount();

    const { result: nextVisit } = renderHook(() => useDeskTheme());

    expect(window.localStorage.getItem(deskThemeStorageKey)).toBe("day");
    expect(nextVisit.current.theme).toBe("day");
    expect(document.documentElement.style.colorScheme).toBe("light");
  });

  it("ignores a stored value that is not a desk theme", () => {
    window.localStorage.setItem(deskThemeStorageKey, "neon");

    const { result } = renderHook(() => useDeskTheme());

    expect(result.current.preference).toBe("terminal");
  });

  it("lets the trader pick a theme from the switcher", async () => {
    render(<DeskWithSwitcher />);

    fireEvent.click(screen.getByRole("combobox", { name: "Thème" }));
    fireEvent.click(await screen.findByRole("option", { name: "Nuit" }));

    expect(document.documentElement.dataset.theme).toBe("night");
    expect(screen.getByRole("combobox", { name: "Thème" })).toHaveTextContent("Nuit");
  });
});
