import { WorkspaceView } from "@pricing/desk-kit/workspaces/WorkspaceView";
import { type Workspace, widgetKinds } from "@pricing/desk-kit/workspaces/workspaces";
import { render, screen, waitFor } from "@testing-library/react";

const width = 1384;
const pageMargins = 24;

const station: Workspace = {
  id: "station",
  name: "Station",
  widgets: [
    { id: "requests", kind: "openRequests", x: 0, y: 0, width: 2, height: 21 },
    { id: "chain", kind: "chain", x: 2, y: 0, width: 7, height: 21 },
    { id: "ticket", kind: "ticket", x: 9, y: 0, width: 3, height: 21 },
  ],
};

it("spreads a workspace over the whole width of the screen, whatever its blocks need", async () => {
  render(
    <div className="terminal" style={{ width, height: 800 }}>
      <main className="terminal-main terminal-main--full">
        <WorkspaceView
          workspaces={{ activeWorkspaceId: station.id, workspaces: [station] }}
          offeredKinds={widgetKinds}
          onChange={() => {}}
          renderWidget={(kind) => <p>{kind}</p>}
          newId={() => "new"}
        />
      </main>
    </div>,
  );

  const ticket = await screen.findByRole("region", { name: "Ticket" });

  await waitFor(() => expect(ticket.getBoundingClientRect().width).toBeGreaterThan(300));
  expect(screen.getByRole("region", { name: "Workspaces" }).getBoundingClientRect().width).toBe(width - pageMargins);
});
