import type { ExplorationRequest } from "@pricing/desk-kit/exploration/explorationFrame";
import { answerTheDesk, type ExplorationViewer } from "./answerTheDesk";

const desk = "https://pricing.example.com";
const request: ExplorationRequest = {
  kind: "explore",
  exploration: { columns: { Client: "string" }, rows: [{ Client: "acme" }], groupedBy: ["Client"], measures: [] },
  isDark: true,
  language: "fr",
};

function framedPage() {
  const listeners: ((event: MessageEvent) => void)[] = [];
  const answers = vi.fn();
  const page = {
    location: new URL("https://explore.pricing.example.com/"),
    parent: { postMessage: answers },
    addEventListener: (_type: string, listener: (event: MessageEvent) => void) => listeners.push(listener),
  } as unknown as Parameters<typeof answerTheDesk>[0];
  const receive = (origin: string, data: unknown) => {
    for (const listener of listeners) {
      listener({ origin, data } as MessageEvent);
    }
  };
  return { page, answers, receive };
}

const settled = () => new Promise((resolve) => setImmediate(resolve));

describe("exploration page framed by the desk", () => {
  it("tells the desk alone that it is ready, then that what it was given is shown", async () => {
    const { page, answers, receive } = framedPage();
    const show = vi.fn<ExplorationViewer["show"]>(async () => undefined);
    await answerTheDesk(page, async () => ({ show }));
    expect(answers.mock.calls).toEqual([[{ kind: "ready" }, desk]]);

    receive(desk, request);
    await settled();

    expect(show).toHaveBeenCalledWith(request);
    expect(answers).toHaveBeenLastCalledWith({ kind: "shown" }, desk);
  });

  it.each([
    ["another origin", "https://evil.example.com", request],
    ["its own origin", "https://explore.pricing.example.com", request],
    ["an unknown kind of message", desk, { kind: "other" }],
    ["an empty message", desk, null],
  ])("ignores %s", async (_reason, origin, data) => {
    const { page, answers, receive } = framedPage();
    const show = vi.fn<ExplorationViewer["show"]>(async () => undefined);
    await answerTheDesk(page, async () => ({ show }));

    receive(origin, data);
    await settled();

    expect(show).not.toHaveBeenCalled();
    expect(answers).toHaveBeenCalledTimes(1);
  });

  it("shows one request at a time, in the order the desk sent them", async () => {
    const { page, receive } = framedPage();
    const finish: (() => void)[] = [];
    const show = vi.fn<ExplorationViewer["show"]>(() => new Promise((resolve) => finish.push(resolve)));
    await answerTheDesk(page, async () => ({ show }));

    receive(desk, request);
    receive(desk, { ...request, isDark: false });
    await settled();
    expect(show).toHaveBeenCalledTimes(1);

    finish[0]?.();
    await settled();
    expect(show).toHaveBeenLastCalledWith({ ...request, isDark: false });
  });

  it("tells the desk when the viewer does not start or cannot show", async () => {
    const stopped = framedPage();
    await answerTheDesk(stopped.page, () => Promise.reject(new Error("no engine")));
    expect(stopped.answers.mock.calls).toEqual([[{ kind: "failed" }, desk]]);

    const refusing = framedPage();
    await answerTheDesk(refusing.page, async () => ({ show: () => Promise.reject(new Error("bad rows")) }));
    refusing.receive(desk, request);
    await settled();
    expect(refusing.answers).toHaveBeenLastCalledWith({ kind: "failed" }, desk);
  });
});
