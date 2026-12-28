import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { afterEach, describe, expect, it, vi } from "vitest";
import { DeskAssistant } from "./DeskAssistant";

type Sent = { path: string; init: RequestInit | undefined };

function assistantOnGateway(
  answer: (signal: AbortSignal | null | undefined) => Response | Promise<Response>,
  isOn = true,
) {
  const sent: Sent[] = [];
  vi.stubGlobal("fetch", async (path: string, init?: RequestInit) => {
    sent.push({ path, init });
    if (path.endsWith("/actions")) {
      return new Response(null, { status: 404 });
    }
    return init?.method === "POST"
      ? answer(init.signal)
      : Response.json({ isOn, tokensSpentToday: 0, dailyTokens: 500_000 });
  });
  const { unmount } = render(
    <QueryClientProvider client={new QueryClient()}>
      <DeskAssistant />
    </QueryClientProvider>,
  );
  return { unmount, questions: () => sent.filter((request) => request.init?.method === "POST") };
}

function streamed(...chunks: string[]) {
  const encoder = new TextEncoder();
  return new Response(
    new ReadableStream({
      start(controller) {
        for (const chunk of chunks) {
          controller.enqueue(encoder.encode(chunk));
        }
        controller.close();
      },
    }),
    { headers: { "Content-Type": "text/event-stream" } },
  );
}

function neverAnswering(signal: AbortSignal | null | undefined) {
  return new Promise<Response>((_, reject) => {
    signal?.addEventListener("abort", () => reject(signal.reason));
  });
}

const input = () => screen.getByRole("textbox", { name: i18next.t("assistant.question") });
const conversation = () => screen.getByRole("log");

function ask(question: string) {
  fireEvent.change(input(), { target: { value: question } });
  fireEvent.click(screen.getByRole("button", { name: i18next.t("assistant.ask") }));
}

describe("DeskAssistant", () => {
  afterEach(() => vi.unstubAllGlobals());

  it.each(["morning", "result"])("asks the %s question since midnight in one click, and only then", async (ready) => {
    const gateway = assistantOnGateway(() =>
      streamed('event: ended\ndata: {"ending":"Answered","tokensSpentToday":10}\n\n'),
    );
    const button = screen.getByRole("button", { name: i18next.t(`assistant.ready.${ready}.label`) });
    expect(gateway.questions()).toHaveLength(0);

    fireEvent.click(button);

    const midnight = new Date();
    midnight.setHours(0, 0, 0, 0);
    const since = midnight.toISOString().replace(".000Z", "Z");
    const text = i18next.t(`assistant.ready.${ready}.question`, { since });
    expect(text).toContain(since);
    expect(await within(conversation()).findByText(text)).toBeInTheDocument();
    expect(gateway.questions().map((question) => question.init?.body)).toEqual([JSON.stringify({ text })]);
    await waitFor(() => expect(button).toBeEnabled());
  });

  it("offers no ready question while an answer is under way", async () => {
    assistantOnGateway(neverAnswering);

    ask("why?");

    const button = screen.getByRole("button", { name: i18next.t("assistant.ready.morning.label") });
    await waitFor(() => expect(button).toBeDisabled());
  });

  it("streams the answer with what was read, whatever the way its bytes are cut, and the tokens of the day", async () => {
    const gateway = assistantOnGateway(() =>
      streamed(
        'event: reading\ndata: {"reading":"describe_spot"}\n\nevent: te',
        'xt\ndata: {"text":"The spot "}\n\nevent: text\ndata: {"te',
        'xt":"fell."}\n\nevent: ended\ndata: {"ending":"Answered","tokensSpentToday":250000}\n\n',
      ),
    );

    ask("  why did the bid move? ");

    expect(await within(conversation()).findByText("The spot fell.")).toBeInTheDocument();
    expect(within(conversation()).getByText("why did the bid move?")).toBeInTheDocument();
    expect(
      within(conversation()).getByText(
        i18next.t("assistant.read", { readings: i18next.t("assistant.readings.describe_spot") }),
      ),
    ).toBeInTheDocument();
    await waitFor(() => expect(conversation()).toHaveAttribute("aria-busy", "false"));
    expect(screen.queryByText(i18next.t("assistant.endings.Unreachable"))).not.toBeInTheDocument();
    expect(screen.getByText(/250/)).toBeInTheDocument();
    const [question] = gateway.questions();
    expect(question?.path).toBe("/api/trader-agent/assistant/questions");
    expect(question?.init?.body).toBe(JSON.stringify({ text: "why did the bid move?" }));
    expect(question?.init?.headers).toMatchObject({ "X-CSRF": "1" });
    expect(input()).toHaveValue("");
  });

  it("tells why an answer ended early", async () => {
    assistantOnGateway(() =>
      streamed('event: ended\ndata: {"ending":"DailyTokensSpent","tokensSpentToday":500000}\n\n'),
    );

    ask("why?");

    expect(await screen.findByText(i18next.t("assistant.endings.DailyTokensSpent"))).toBeInTheDocument();
  });

  it.each([
    ["refuses", () => new Response(null, { status: 503 })],
    ["breaks off", () => streamed('event: text\ndata: {"text":"The"}\n\n')],
  ])("says the assistant cannot be reached when it %s, and lets the trader ask again", async (_, answer) => {
    const gateway = assistantOnGateway(answer);

    ask("why?");
    expect(await screen.findByText(i18next.t("assistant.endings.Unreachable"))).toBeInTheDocument();
    ask("again");

    await waitFor(() => expect(gateway.questions()).toHaveLength(2));
    await waitFor(() => expect(screen.getAllByText(i18next.t("assistant.endings.Unreachable"))).toHaveLength(2));
    expect(within(conversation()).getAllByRole("listitem")).toHaveLength(2);
  });

  it("invites the trader to ask, then says it is answering, and shows no ending once answered", async () => {
    let finish: (response: Response) => void = () => undefined;
    assistantOnGateway(() => new Promise<Response>((resolve) => (finish = resolve)));
    expect(conversation()).toHaveTextContent(i18next.t("assistant.empty"));
    expect(screen.getByRole("button", { name: i18next.t("assistant.ask") })).toBeDisabled();

    ask("why?");

    expect(conversation()).not.toHaveTextContent(i18next.t("assistant.empty"));
    expect(conversation()).toHaveTextContent(i18next.t("assistant.answering"));
    expect(conversation()).toHaveAttribute("aria-busy", "true");
    finish(streamed('event: text\ndata: {"text":"Because."}\n\nevent: ended\ndata: {"ending":"Answered"}\n\n'));

    await waitFor(() => expect(conversation()).toHaveAttribute("aria-busy", "false"));
    expect(within(conversation()).getByRole("listitem")).toHaveTextContent(/^why\?Because\.$/);
  });

  it("ignores an event it does not know and tells an unknown ending as an answer cut short", async () => {
    assistantOnGateway(() =>
      streamed(
        'event: proposal\ndata: {"text":"never shown"}\n\nevent: reading\ndata: {"reading":"describe_weather"}\n\n',
        'event: ended\ndata: {"ending":"Evicted"}\n\n',
      ),
    );

    ask("why?");

    expect(await screen.findByText(i18next.t("assistant.endings.CutShort"))).toBeInTheDocument();
    expect(within(conversation()).getByRole("listitem")).toHaveTextContent(
      `why?${i18next.t("assistant.endings.CutShort")}`,
    );
  });

  it("names several readings in one line", async () => {
    assistantOnGateway(() =>
      streamed(
        'event: reading\ndata: {"reading":"describe_spot"}\n\nevent: reading\ndata: {"reading":"describe_desk"}\n\n',
      ),
    );

    ask("why?");

    const readings = ["describe_spot", "describe_desk"] as const;
    expect(
      await screen.findByText(
        i18next.t("assistant.read", {
          readings: readings.map((reading) => i18next.t(`assistant.readings.${reading}`)).join(", "),
        }),
      ),
    ).toBeInTheDocument();
  });

  it("stops the answer when the panel is closed", async () => {
    let asked: AbortSignal | null | undefined;
    const gateway = assistantOnGateway((signal) => {
      asked = signal;
      return neverAnswering(signal);
    });
    ask("why?");
    await waitFor(() => expect(asked?.aborted).toBe(false));

    gateway.unmount();

    expect(asked?.aborted).toBe(true);
  });

  it("does not send a question while its characters are being composed", () => {
    const gateway = assistantOnGateway(neverAnswering);
    fireEvent.change(input(), { target: { value: "なぜ" } });

    fireEvent.keyDown(input(), { key: "Enter", isComposing: true });
    fireEvent.keyDown(input(), { key: "a" });

    expect(gateway.questions()).toHaveLength(0);
  });

  it("stops an answer under way", async () => {
    assistantOnGateway(neverAnswering);
    ask("why?");

    fireEvent.click(await screen.findByRole("button", { name: i18next.t("assistant.stop") }));

    expect(await screen.findByText(i18next.t("assistant.endings.Stopped"))).toBeInTheDocument();
  });

  it("asks on Enter, not on Shift+Enter, and one question at a time", async () => {
    const gateway = assistantOnGateway(neverAnswering);
    fireEvent.keyDown(input(), { key: "Enter" });
    fireEvent.change(input(), { target: { value: "one" } });
    fireEvent.keyDown(input(), { key: "Enter", shiftKey: true });
    expect(gateway.questions()).toHaveLength(0);

    fireEvent.keyDown(input(), { key: "Enter" });
    fireEvent.change(input(), { target: { value: "two" } });
    fireEvent.keyDown(input(), { key: "Enter" });

    await waitFor(() => expect(gateway.questions()).toHaveLength(1));
    expect(input()).toHaveValue("two");
  });
});
