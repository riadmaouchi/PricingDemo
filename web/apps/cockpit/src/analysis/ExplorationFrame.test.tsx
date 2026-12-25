import type { Exploration } from "@pricing/desk-kit/exploration/explorationFrame";
import { act, cleanup, render, renderHook, screen, waitFor } from "@testing-library/react";
import i18next from "i18next";
import { ExplorationFrame } from "./ExplorationFrame";
import { useRequestExploration } from "./requestExploration";
import type { AnalysedRequest } from "./settledRequests";

const exploration: Exploration = { columns: { Client: "string" }, rows: [], groupedBy: [], measures: [] };
const address = `${window.location.protocol}//localhost:5175`;

const frame = () => screen.getByTitle<HTMLIFrameElement>(i18next.t("requestAnalysis.exploration"));

function answer(kind: string, origin = address, source: MessageEventSource | null = frame().contentWindow) {
  act(() => {
    window.dispatchEvent(new MessageEvent("message", { data: { kind }, origin, source }));
  });
}

function sentToTheFrame() {
  const contentWindow = frame().contentWindow;
  if (!contentWindow) {
    throw new Error("the frame has no window");
  }
  return vi.spyOn(contentWindow, "postMessage").mockImplementation(() => undefined);
}

describe("free exploration in its isolated frame", () => {
  afterEach(() => {
    cleanup();
    delete document.documentElement.dataset.theme;
  });

  it("frames the exploration page of the desk, unable to navigate the desk or open windows", () => {
    render(<ExplorationFrame exploration={exploration} />);

    expect(frame()).toHaveAttribute("src", `${address}/`);
    expect(frame()).toHaveAttribute("sandbox", "allow-scripts allow-same-origin");
    expect(frame()).toHaveAttribute("referrerpolicy", "no-referrer");
    expect(screen.getByRole("status", { name: i18next.t("requestAnalysis.exploring") })).toBeInTheDocument();
  });

  it("sends the rows to that page alone once it is ready, and again when they or the theme change", async () => {
    const { rerender } = render(<ExplorationFrame exploration={exploration} />);
    const sent = sentToTheFrame();
    expect(sent).not.toHaveBeenCalled();

    answer("ready");
    expect(sent.mock.calls).toEqual([[{ kind: "explore", exploration, isDark: true, language: "fr" }, address]]);
    answer("shown");
    expect(sent).toHaveBeenCalledTimes(1);
    expect(screen.queryByRole("status")).toBeNull();

    const more = { ...exploration, rows: [{ Client: "acme" }] };
    rerender(<ExplorationFrame exploration={more} />);
    expect(sent).toHaveBeenLastCalledWith(expect.objectContaining({ exploration: more }), address);

    document.documentElement.dataset.theme = "day";
    await waitFor(() => expect(sent).toHaveBeenLastCalledWith(expect.objectContaining({ isDark: false }), address));
  });

  it("speaks the language of the trader", async () => {
    await i18next.changeLanguage("en");
    render(<ExplorationFrame exploration={exploration} />);
    const sent = sentToTheFrame();

    answer("ready");

    expect(sent).toHaveBeenCalledWith(expect.objectContaining({ language: "en" }), address);
    cleanup();
    await i18next.changeLanguage("fr");
  });

  it("stays open once ready, however long the trader explores", async () => {
    render(<ExplorationFrame exploration={exploration} openingTimeInMilliseconds={20} />);
    sentToTheFrame();
    answer("ready");

    await new Promise((resolve) => setTimeout(resolve, 40));

    expect(frame()).toBeInTheDocument();
  });

  it("listens to neither another origin nor another window", () => {
    render(<ExplorationFrame exploration={exploration} />);
    const sent = sentToTheFrame();

    answer("ready", "https://evil.example.com");
    answer("ready", address, window);

    expect(sent).not.toHaveBeenCalled();
  });

  it("gives the address to check when the page does not open or fails", async () => {
    const hint = i18next.t("requestAnalysis.explorationUnavailableHint", { address });
    render(<ExplorationFrame exploration={exploration} openingTimeInMilliseconds={0} />);
    expect(await screen.findByText(hint)).toBeInTheDocument();
    expect(hint).toContain(address);
    cleanup();

    render(<ExplorationFrame exploration={exploration} />);
    answer("failed");
    expect(screen.getByText(i18next.t("requestAnalysis.explorationUnavailable"))).toBeInTheDocument();
  });
});

describe("requests given to the exploration", () => {
  const analysed: AnalysedRequest = {
    requestId: "r1",
    client: "acme-capital",
    underlying: "SPX",
    expiry: "2027-01-29",
    strategy: "Call",
    outcome: "Traded",
    settledAt: "2026-12-24T15:30:00Z",
    traded: 1,
    contracts: 3,
    markOut: -30,
  };

  it("follows the requests of the period", () => {
    const { result, rerender } = renderHook(({ requests }) => useRequestExploration(requests), {
      initialProps: { requests: [analysed] },
    });

    rerender({ requests: [analysed, analysed] });

    expect(result.current.rows).toHaveLength(2);
  });

  it("names the columns as the desk does and starts by client then underlying", () => {
    const { result } = renderHook(() => useRequestExploration([analysed, { ...analysed, expiry: "", markOut: null }]));

    expect(result.current.columns).toEqual({
      Client: "string",
      "Sous-jacent": "string",
      Échéance: "date",
      Stratégie: "string",
      Issue: "string",
      "Terminée le": "datetime",
      Demandes: "integer",
      Traitées: "integer",
      "Contrats traités": "float",
      "Résultat après trade ($)": "float",
    });
    expect(result.current.rows[0]).toEqual({
      Client: "acme-cap",
      "Sous-jacent": "SPX",
      Échéance: "2027-01-29",
      Stratégie: "Call",
      Issue: "Traitée",
      "Terminée le": Date.UTC(2026, 11, 24, 15, 30),
      Demandes: 1,
      Traitées: 1,
      "Contrats traités": 3,
      "Résultat après trade ($)": -30,
    });
    expect(result.current.rows[1]).toMatchObject({ Échéance: null, "Résultat après trade ($)": null });
    expect(result.current.groupedBy).toEqual(["Client", "Sous-jacent"]);
    expect(result.current.measures).toEqual(["Demandes", "Traitées", "Contrats traités", "Résultat après trade ($)"]);
  });
});
