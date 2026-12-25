import type { ExplorationRequest } from "@pricing/desk-kit/exploration/explorationFrame";
import { startViewer } from "./perspectiveViewer";

const engine = vi.hoisted(() => ({ table: vi.fn(), init: vi.fn() }));

vi.mock("@perspective-dev/client", () => ({ default: { worker: async () => engine }, init: engine.init }));
vi.mock("@perspective-dev/viewer", () => ({}));
vi.mock("@perspective-dev/viewer-charts", () => ({}));
vi.mock("@perspective-dev/viewer-datagrid", () => ({}));

const requestOf = (overrides: Partial<ExplorationRequest> = {}): ExplorationRequest => ({
  kind: "explore",
  exploration: {
    columns: { Client: "string", Demandes: "integer" },
    rows: [{ Client: "acme", Demandes: 1 }],
    groupedBy: ["Client"],
    measures: ["Demandes"],
  },
  isDark: true,
  language: "fr",
  ...overrides,
});

function pageWithAViewer() {
  const viewer = Object.assign(document.createElement("perspective-viewer"), { load: vi.fn(), restore: vi.fn() });
  document.body.append(viewer);
  return viewer;
}

const tableOpened = async (index: number) => {
  const opened = await engine.table.mock.results[index]?.value;
  if (!opened) {
    throw new Error(`table ${index} was never opened`);
  }
  return opened;
};

const frenchTexts = () => document.head.querySelectorAll("link[rel=stylesheet]");

describe("viewer of the exploration page", () => {
  beforeEach(() => {
    vi.stubGlobal(
      "fetch",
      vi.fn(async (address: string) => address),
    );
    engine.table.mockImplementation(async () => ({ replace: vi.fn(), delete: vi.fn() }));
  });

  afterEach(() => {
    document.body.replaceChildren();
    document.head.replaceChildren();
    vi.unstubAllGlobals();
    vi.clearAllMocks();
  });

  it("groups what the desk sent, in its theme and language", async () => {
    const viewer = pageWithAViewer();
    const started = await startViewer();
    const [assets] = engine.init.mock.calls[0] ?? [];
    expect(await assets.viewer).toContain("perspective-viewer.wasm");
    expect(await assets.server).toContain("perspective-server.wasm");
    expect(viewer.load).toHaveBeenCalledWith(engine);

    await started.show(requestOf());

    const { columns, rows } = requestOf().exploration;
    expect(engine.table).toHaveBeenCalledWith(columns, { name: "exploration-1" });
    expect((await tableOpened(0)).replace).toHaveBeenCalledWith(rows);
    expect(viewer.restore).toHaveBeenCalledWith({
      table: "exploration-1",
      plugin: "Datagrid",
      group_by: ["Client"],
      columns: ["Demandes"],
      settings: true,
      theme: "Pro Dark",
    });
    expect(document.documentElement.lang).toBe("fr");
    expect(frenchTexts()).toHaveLength(1);
  });

  it("keeps the layout of the trader when only the rows or the theme change", async () => {
    const viewer = pageWithAViewer();
    const started = await startViewer();
    await started.show(requestOf());
    const rows = [{ Client: "bay", Demandes: 1 }];

    await started.show(requestOf({ exploration: { ...requestOf().exploration, rows }, isDark: false }));

    expect(engine.table).toHaveBeenCalledTimes(1);
    expect((await tableOpened(0)).replace).toHaveBeenLastCalledWith(rows);
    expect(viewer.restore).toHaveBeenLastCalledWith({ theme: "Pro Light" });
    expect(frenchTexts()).toHaveLength(1);
  });

  it("starts from a new table when the columns change with the language, and lets the previous one go", async () => {
    const viewer = pageWithAViewer();
    const started = await startViewer();
    await started.show(requestOf());

    await started.show(
      requestOf({
        exploration: { columns: { Client: "string", Requests: "integer" }, rows: [], groupedBy: [], measures: [] },
        language: "en",
      }),
    );

    expect(viewer.restore).toHaveBeenLastCalledWith(expect.objectContaining({ table: "exploration-2" }));
    expect((await tableOpened(0)).delete).toHaveBeenCalledWith({ lazy: true });
    expect((await tableOpened(1)).delete).not.toHaveBeenCalled();
    expect(document.documentElement.lang).toBe("en");
    expect(frenchTexts()).toHaveLength(0);
  });

  it("does not start on a page without a viewer", async () => {
    await expect(startViewer()).rejects.toThrow("no viewer");
  });
});
