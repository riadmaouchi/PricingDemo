import { fireEvent, render, screen, within } from "@testing-library/react";
import i18next from "i18next";
import { useState } from "react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { WorkspaceView } from "./WorkspaceView";
import type { WidgetKind } from "./widgetKinds";
import { mostWidgetsPerWorkspace, mostWorkspaces, type UserWorkspaces } from "./workspaces";

const offered: readonly WidgetKind[] = ["chain", "positions", "markets"];

const morning: UserWorkspaces = {
  activeWorkspaceId: "morning",
  workspaces: [
    {
      id: "morning",
      name: "Morning",
      widgets: [
        { id: "chain", kind: "chain", x: 0, y: 0, width: 8, height: 16 },
        { id: "positions", kind: "positions", x: 8, y: 0, width: 4, height: 16 },
        { id: "smile", kind: "smile", x: 0, y: 16, width: 4, height: 4 },
      ],
    },
    { id: "expiry", name: "Expiry", widgets: [] },
  ],
};

function Harness({
  initial,
  onState,
  defaultsOf,
}: Readonly<{
  initial: UserWorkspaces;
  onState?: (state: UserWorkspaces) => void;
  defaultsOf?: () => UserWorkspaces;
}>) {
  const [state, setState] = useState(initial);
  let next = 0;
  return (
    <WorkspaceView
      workspaces={state}
      offeredKinds={offered}
      onChange={(change) =>
        setState((current) => {
          const changed = change(current);
          onState?.(changed);
          return changed;
        })
      }
      renderWidget={(kind) => <p>content of {kind}</p>}
      newId={() => `new-${++next}`}
      defaultsOf={defaultsOf}
    />
  );
}

describe("the workspaces of a trader", () => {
  it("shows the active workspace with the widgets it may offer, each with its content", () => {
    render(<Harness initial={morning} />);

    const tabs = screen.getByRole("tablist", { name: "Mes espaces de travail" });
    expect(within(tabs).getByRole("tab", { name: "Morning" })).toHaveAttribute("aria-selected", "true");
    expect(within(tabs).getByRole("tab", { name: "Expiry" })).toHaveAttribute("aria-selected", "false");
    expect(screen.getByRole("region", { name: "Chaîne d'options" })).toHaveTextContent("content of chain");
    expect(screen.getByRole("region", { name: "Positions" })).toHaveTextContent("content of positions");
    expect(screen.queryByRole("region", { name: "Smile" })).toBeNull();
    expect(screen.queryByText("Cet espace est vide", { exact: false })).toBeNull();
  });

  it("switches, creates, renames and deletes workspaces, never the last one", () => {
    const states: UserWorkspaces[] = [];
    render(<Harness initial={morning} onState={(state) => states.push(state)} />);

    fireEvent.click(screen.getByRole("tab", { name: "Expiry" }));
    expect(screen.getByRole("tab", { name: "Expiry" })).toHaveAttribute("aria-selected", "true");
    expect(screen.getByText("Cet espace est vide", { exact: false })).toBeInTheDocument();

    fireEvent.click(screen.getByRole("button", { name: "Nouvel espace" }));
    expect(screen.getByRole("tab", { name: "Espace 3" })).toHaveAttribute("aria-selected", "true");

    fireEvent.click(screen.getByRole("button", { name: "Renommer" }));
    fireEvent.change(screen.getByRole("textbox", { name: "Nom de l'espace" }), { target: { value: "Christmas" } });
    fireEvent.click(screen.getByRole("button", { name: "Enregistrer" }));
    expect(screen.getByRole("tab", { name: "Christmas" })).toBeInTheDocument();

    fireEvent.click(screen.getByRole("button", { name: "Supprimer l'espace" }));
    expect(screen.queryByRole("tab", { name: "Christmas" })).toBeNull();
    expect(states.at(-1)?.workspaces.map((workspace) => workspace.id)).toEqual(["morning", "expiry"]);
  });

  it("refuses an eleventh workspace and deleting the only one", () => {
    const full: UserWorkspaces = {
      activeWorkspaceId: "w0",
      workspaces: Array.from({ length: mostWorkspaces }, (_, index) => ({
        id: `w${index}`,
        name: `W${index}`,
        widgets: [],
      })),
    };
    const { unmount } = render(<Harness initial={full} />);
    expect(screen.getByRole("button", { name: "Nouvel espace" })).toBeDisabled();
    unmount();

    render(
      <Harness
        initial={{ activeWorkspaceId: "expiry", workspaces: [{ id: "expiry", name: "Expiry", widgets: [] }] }}
      />,
    );
    expect(screen.getByRole("button", { name: "Supprimer l'espace" })).toBeDisabled();
  });

  it("adds an offered widget and refuses a thirteenth", () => {
    render(<Harness initial={morning} />);
    const add = screen.getByRole("combobox", { name: /Ajouter/ });
    expect(
      within(add)
        .getAllByRole("option")
        .map((option) => option.textContent),
    ).toEqual(["un widget…", "Chaîne d'options", "Positions", "Marchés"]);

    fireEvent.change(add, { target: { value: "markets" } });
    expect(screen.getByRole("region", { name: "Marchés" })).toHaveTextContent("content of markets");
    fireEvent.change(add, { target: { value: "" } });

    const full: UserWorkspaces = {
      activeWorkspaceId: "full",
      workspaces: [
        {
          id: "full",
          name: "Full",
          widgets: Array.from({ length: mostWidgetsPerWorkspace }, (_, index) => ({
            id: `w${index}`,
            kind: "chain" as const,
            x: 0,
            y: index,
            width: 1,
            height: 1,
          })),
        },
      ],
    };
    render(<Harness initial={full} />);
    expect(screen.getAllByRole("combobox", { name: /Ajouter/ })[1]).toBeDisabled();
  });

  it("moves, resizes and removes a widget from its header with the keyboard", () => {
    const states: UserWorkspaces[] = [];
    render(<Harness initial={morning} onState={(state) => states.push(state)} />);
    const positions = () => states.at(-1)?.workspaces[0]?.widgets.find((widget) => widget.id === "positions");

    fireEvent.click(screen.getByRole("button", { name: "Disposer Positions au clavier" }));
    for (const [label, expected] of [
      ["Déplacer Positions à gauche", { x: 7 }],
      ["Déplacer Positions à droite", { x: 8 }],
      ["Déplacer Positions vers le bas", { y: 1 }],
      ["Déplacer Positions vers le haut", { y: 0 }],
      ["Rétrécir Positions", { width: 3 }],
      ["Élargir Positions", { width: 4 }],
      ["Raccourcir Positions", { height: 15 }],
      ["Allonger Positions", { height: 16 }],
    ] as const) {
      fireEvent.click(screen.getByRole("button", { name: label }));
      expect(positions()).toMatchObject(expected);
    }

    fireEvent.click(screen.getByRole("button", { name: "Retirer Positions" }));
    expect(screen.queryByRole("region", { name: "Positions" })).toBeNull();
  });

  it("puts the active workspace back to its starting layout, the other workspaces untouched", () => {
    const states: UserWorkspaces[] = [];
    const starting: UserWorkspaces = {
      activeWorkspaceId: "d1",
      workspaces: [
        { id: "d1", name: "Morning", widgets: [{ id: "d-chain", kind: "chain", x: 0, y: 0, width: 12, height: 16 }] },
      ],
    };
    render(<Harness initial={morning} onState={(state) => states.push(state)} defaultsOf={() => starting} />);

    fireEvent.click(screen.getByRole("button", { name: "Disposition de départ" }));

    const reset = states.at(-1);
    expect(reset?.workspaces[0]?.widgets).toEqual(starting.workspaces[0]?.widgets);
    expect(reset?.workspaces[0]?.id).toBe(morning.workspaces[0]?.id);
    expect(reset?.workspaces[1]).toEqual(morning.workspaces[1]);
    expect(screen.queryByRole("region", { name: "Positions" })).toBeNull();
  });

  it("offers no reset when the host knows no starting layout", () => {
    render(<Harness initial={morning} />);

    expect(screen.queryByRole("button", { name: "Disposition de départ" })).toBeNull();
  });

  describe("on a phone", () => {
    afterEach(() => {
      vi.restoreAllMocks();
    });

    it("stacks the widgets of the workspace in reading order, top to bottom then left to right", () => {
      vi.spyOn(window, "matchMedia").mockImplementation(
        (query: string) =>
          ({
            matches: query === "(max-width: 640px)",
            media: query,
            addEventListener: () => {},
            removeEventListener: () => {},
          }) as unknown as MediaQueryList,
      );
      const scattered: UserWorkspaces = {
        activeWorkspaceId: "morning",
        workspaces: [
          {
            id: "morning",
            name: "Morning",
            widgets: [
              { id: "markets", kind: "markets", x: 0, y: 16, width: 12, height: 8 },
              { id: "positions", kind: "positions", x: 8, y: 0, width: 4, height: 16 },
              { id: "chain", kind: "chain", x: 0, y: 0, width: 8, height: 16 },
            ],
          },
        ],
      };

      render(<Harness initial={scattered} />);

      const stack = screen.getByRole("list", { name: "Morning" });
      expect(
        within(stack)
          .getAllByRole("listitem")
          .map((item) => item.textContent),
      ).toEqual([
        expect.stringContaining("content of chain"),
        expect.stringContaining("content of positions"),
        expect.stringContaining("content of markets"),
      ]);
    });
  });

  describe("full screen", () => {
    let fullScreenElement: Element | null = null;

    afterEach(() => {
      fullScreenElement = null;
      vi.restoreAllMocks();
      Reflect.deleteProperty(document, "fullscreenEnabled");
      Reflect.deleteProperty(document, "fullscreenElement");
      Reflect.deleteProperty(document, "exitFullscreen");
      Reflect.deleteProperty(HTMLElement.prototype, "requestFullscreen");
    });

    function browserWithFullScreen() {
      Object.defineProperty(document, "fullscreenEnabled", { configurable: true, value: true });
      Object.defineProperty(document, "fullscreenElement", { configurable: true, get: () => fullScreenElement });
      const enter = vi.fn(async function (this: HTMLElement) {
        fullScreenElement = this;
        document.dispatchEvent(new Event("fullscreenchange"));
      });
      const leave = vi.fn(async () => {
        fullScreenElement = null;
        document.dispatchEvent(new Event("fullscreenchange"));
      });
      Object.defineProperty(HTMLElement.prototype, "requestFullscreen", { configurable: true, value: enter });
      Object.defineProperty(document, "exitFullscreen", { configurable: true, value: leave });
      return { enter, leave };
    }

    it("puts the workspace alone on the whole screen and back", async () => {
      const { enter, leave } = browserWithFullScreen();
      render(<Harness initial={morning} />);

      fireEvent.click(screen.getByRole("button", { name: i18next.t("workspaces.fullScreen") }));

      expect(enter).toHaveBeenCalledOnce();
      expect(enter.mock.contexts[0]).toBe(screen.getByRole("region", { name: i18next.t("workspaces.title") }));
      const leaving = await screen.findByRole("button", { name: i18next.t("workspaces.leaveFullScreen") });
      expect(leaving).toHaveAttribute("aria-pressed", "true");

      fireEvent.click(leaving);

      expect(leave).toHaveBeenCalledOnce();
      expect(await screen.findByRole("button", { name: i18next.t("workspaces.fullScreen") })).toHaveAttribute(
        "aria-pressed",
        "false",
      );
    });

    it("offers no full screen where the browser has none", () => {
      render(<Harness initial={morning} />);

      expect(screen.queryByRole("button", { name: i18next.t("workspaces.fullScreen") })).toBeNull();
    });
  });
});
