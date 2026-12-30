import { WorkspaceView } from "@pricing/desk-kit/workspaces/WorkspaceView";
import { widgetKinds } from "@pricing/desk-kit/workspaces/widgetKinds";
import type { Workspace } from "@pricing/desk-kit/workspaces/workspaces";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor } from "@testing-library/react";
import { addCockpitViewMessages } from "../apps/cockpit/src/i18n/cockpitViewMessages";
import { WindowButton } from "../apps/cockpit/src/shell/PanelWindowOpener";
import { LinkedWidget, WidgetGroupChoice } from "../apps/cockpit/src/workspaces/LinkedWidget";
import { groupOf } from "../apps/cockpit/src/workspaces/linkedWidgets";

addCockpitViewMessages();

const positionsName = "Positions of the underlying";

vi.mock("@pricing/desk-kit/chains/useOptionChainStream", () => ({
  useOptionChainStream: () => ({ board: null, status: "streaming" }),
}));

const linked: Workspace = {
  id: "linked",
  name: "Linked",
  widgets: [
    { id: "smile", kind: "smile", x: 0, y: 0, width: 3, height: 12, group: "blue" },
    { id: "greeks", kind: "greeks", x: 3, y: 0, width: 5, height: 12, group: "orange" },
    { id: "result", kind: "underlyingPositions", x: 8, y: 0, width: 3, height: 12 },
  ],
};

it("keeps the chain of a colour and its choice whole in a narrow widget", async () => {
  vi.stubGlobal("fetch", async () =>
    Response.json(["2030-01-25", "2030-02-22", "2030-03-29", "2030-06-28", "2030-09-27", "2030-12-27"]),
  );
  render(
    <QueryClientProvider client={new QueryClient()}>
      <div className="terminal" style={{ width: 1384, height: 400 }}>
        <main className="terminal-main terminal-main--full">
          <WorkspaceView
            workspaces={{ activeWorkspaceId: linked.id, workspaces: [linked] }}
            offeredKinds={widgetKinds}
            onChange={() => {}}
            renderWidget={(kind, widget) => {
              const group = groupOf(widget);
              return group === null ? (
                <p>{kind}</p>
              ) : (
                <LinkedWidget
                  group={group}
                  chain={{ underlyingSymbol: "BTC", expiryDate: "2030-02-22" }}
                  onChain={() => {}}
                >
                  {() => <p>{kind}</p>}
                </LinkedWidget>
              );
            }}
            controlOf={(widget) => (
              <>
                <WidgetGroupChoice widget={widget.kind} group={groupOf(widget)} onGroup={() => {}} />
                <WindowButton
                  label={`Open ${widget.kind}`}
                  size="icon-xs"
                  panelOf={() => ({ path: "", name: "", title: "" })}
                />
              </>
            )}
            newId={() => "new"}
          />
        </main>
      </div>
    </QueryClientProvider>,
  );

  const smile = await screen.findByRole("region", { name: "Smile" });
  await waitFor(() => expect(smile.querySelectorAll(".expiry-tab").length).toBe(6));
  const edges = smile.getBoundingClientRect();
  const within = (element: Element | null | undefined) => {
    const box = element?.getBoundingClientRect() ?? new DOMRect();
    return box.width > 0 && box.left >= edges.left && box.right <= edges.right;
  };
  expect(within(smile.querySelector(".widget-group"))).toBe(true);
  expect(within(smile.querySelector(".linked-widget-underlying"))).toBe(true);
  expect(within(smile.querySelector(".expiry-strip"))).toBe(true);
  for (const kind of ["Smile", positionsName]) {
    const header = screen.getByRole("region", { name: kind }).querySelector(".workspace-widget-header");
    expect(header?.scrollWidth).toBeLessThanOrEqual(header?.clientWidth ?? 0);
  }
  const colourOf = (kind: string) =>
    getComputedStyle(screen.getByRole("region", { name: kind }).querySelector(".widget-group-colour") as Element)
      .backgroundColor;
  expect(new Set(["Smile", "Greeks of the book", positionsName].map(colourOf)).size).toBe(3);
});
