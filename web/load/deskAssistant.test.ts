import { beforeEach, describe, expect, it, vi } from "vitest";

const { counted, get, post, signIn, sleep, vu } = vi.hoisted(() => {
  vi.stubGlobal("__ENV", { DESK_URL: "https://desk.example", UNDERLYING: "ETH" });
  return {
    counted: [] as string[],
    get: vi.fn(),
    post: vi.fn(),
    signIn: vi.fn(),
    sleep: vi.fn(),
    vu: { idInTest: 3 },
  };
});

vi.mock("k6", () => ({ sleep }));
vi.mock("k6/execution", () => ({ default: { vu } }));
vi.mock("k6/http", () => ({ default: { get, post } }));
vi.mock("k6/metrics", () => {
  class CountedMetric {
    readonly name: string;
    constructor(name: string) {
      this.name = name;
    }
    add(value: number) {
      counted.push(`${this.name} ${value}`);
    }
  }
  return { Counter: CountedMetric, Trend: CountedMetric };
});
vi.mock("./deskSession.ts", () => ({ signIn }));

const simulatedAnswer =
  'event: text\ndata: {"text":"Simulated model, no real one was asked."}\n\nevent: ended\ndata: {"ending":"Answered"}\n\n';

function deskAnswering({
  isOn = true,
  secondsBetweenLooks = 15,
  question = simulatedAnswer,
  questionStatus = 200,
  lookStatus = 200,
}) {
  get.mockReturnValue({ status: 200, json: () => ({ isOn, secondsBetweenLooks }) });
  post.mockImplementation((address: string) =>
    address.endsWith("/looks")
      ? { status: lookStatus, body: "", timings: { duration: 12 } }
      : { status: questionStatus, body: question, timings: { duration: 80 } },
  );
}

const load = () => import("./deskAssistant.ts");

describe("traders using the assistant during the desk load", () => {
  beforeEach(() => {
    vi.resetModules();
    vi.clearAllMocks();
    counted.length = 0;
    signIn.mockImplementation((_: string, username: string) => ({ jar: username, username }));
  });

  it("sends no load to an assistant that asks a real model, after a single question", async () => {
    deskAnswering({ question: 'event: ended\ndata: {"ending":"Answered"}\n\n' });

    const { setup } = await load();

    expect(setup).toThrow("asks a real model, whose answers are billed");
    expect(post).toHaveBeenCalledOnce();
  });

  it.each([{ isOn: false }, { secondsBetweenLooks: 0 }])("asks nothing when the desk answers %o", async (status) => {
    deskAnswering(status);

    const { setup } = await load();

    expect(setup).toThrow("is off or does not watch the desk");
    expect(post).not.toHaveBeenCalled();
  });

  it("has each trader look at the desk and ask a question, at the pace of the cockpit, signed in once", async () => {
    deskAnswering({});
    const { default: askAndWatch, setup } = await load();
    const pace = setup();
    post.mockClear();

    askAndWatch(pace);
    askAndWatch(pace);

    expect(signIn.mock.calls.map(([, username]) => username)).toEqual(["load-trader-200", "load-trader-198"]);
    expect(post.mock.calls.map(([address]) => address)).toEqual([
      "https://desk.example/api/trader-agent/assistant/looks",
      "https://desk.example/api/trader-agent/assistant/questions",
      "https://desk.example/api/trader-agent/assistant/looks",
      "https://desk.example/api/trader-agent/assistant/questions",
    ]);
    expect(JSON.parse(post.mock.calls[1]?.[1])).toEqual({ text: 'describe_spot {"underlyingSymbol":"ETH"}' });
    expect(post.mock.calls[1]?.[2]).toMatchObject({ jar: "load-trader-198", headers: { "X-CSRF": "1" } });
    expect(sleep.mock.calls).toEqual([[15], [15]]);
    expect(counted.slice(0, 4)).toEqual([
      "desk_assistant_looks 1",
      "desk_assistant_look_duration 12",
      "desk_assistant_answers 1",
      "desk_assistant_answer_duration 80",
    ]);
  });

  it("counts a refused look and a question cut short as failures", async () => {
    const warned = vi.spyOn(console, "warn").mockImplementation(() => undefined);
    deskAnswering({ lookStatus: 503, question: 'event: ended\ndata: {"ending":"TooSlow"}\n\n' });
    const { default: askAndWatch } = await load();

    askAndWatch({ secondsBetweenLooks: 15 });

    expect(counted).toEqual(["desk_assistant_failures 1", "desk_assistant_failures 1"]);
    expect(warned).toHaveBeenCalledTimes(2);
  });

  it("stops a trader who cannot sign in", async () => {
    signIn.mockReturnValue("Keycloak refused load-trader-198 (HTTP 401)");
    const { default: askAndWatch } = await load();

    expect(() => askAndWatch({ secondsBetweenLooks: 15 })).toThrow("Keycloak refused");
    expect(post).not.toHaveBeenCalled();
    expect(counted).toEqual(["desk_assistant_failures 1"]);
  });
});
