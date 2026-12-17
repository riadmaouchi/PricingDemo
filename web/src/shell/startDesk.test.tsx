import { screen, waitFor } from "@testing-library/react";
import { startDesk } from "./startDesk";
import { loadWebVitalListeners, reportWebVitals, sendToGateway } from "./webVitals";

vi.mock("./webVitals", () => ({
  loadWebVitalListeners: vi.fn(async () => [() => {}]),
  reportWebVitals: vi.fn(),
  sendToGateway: vi.fn(),
}));

describe("start of a desk page", () => {
  afterEach(() => {
    document.body.innerHTML = "";
  });

  it("renders the application into the root of the page", async () => {
    document.body.innerHTML = '<div id="root"></div>';

    startDesk(<p>desk ready</p>);

    expect(await screen.findByText("desk ready")).toBeInTheDocument();
    expect(document.getElementById("root")).toContainElement(screen.getByText("desk ready"));
  });

  it("reports the web vitals of the page to the gateway once their library is loaded", async () => {
    document.body.innerHTML = '<div id="root"></div>';

    startDesk(<p>desk ready</p>);

    await waitFor(() => expect(reportWebVitals).toHaveBeenCalledTimes(1));
    expect(vi.mocked(reportWebVitals).mock.calls[0]?.[0]).toBe(sendToGateway);
    expect(vi.mocked(reportWebVitals).mock.calls[0]?.[1]).toHaveLength(1);
  });

  it("starts the desk even when the web vitals library cannot be loaded", async () => {
    vi.mocked(reportWebVitals).mockClear();
    vi.mocked(loadWebVitalListeners).mockRejectedValueOnce(new Error("offline"));
    document.body.innerHTML = '<div id="root"></div>';

    startDesk(<p>desk without vitals</p>);

    expect(await screen.findByText("desk without vitals")).toBeInTheDocument();
    expect(reportWebVitals).not.toHaveBeenCalled();
  });

  it("renders nothing on a page without a root", () => {
    document.body.innerHTML = "<main></main>";

    startDesk(<p>never shown</p>);

    expect(screen.queryByText("never shown")).toBeNull();
  });
});
