import { chainLayoutStorageKey, defaultChainLayout } from "@pricing/desk-kit/chains/chainLayout";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { DeskAssistant } from "./DeskAssistant";
import { DeskWatch, deskWatchStorageKey } from "./DeskWatch";

type Answering = (signal: AbortSignal | null | undefined) => Response | Promise<Response>;

const seen =
  'event: seen\ndata: {"events":[{"kind":"RequestOpened"},{"kind":"VenueWentSilent"},{"kind":"Unknown"}]}\n\n';
const answered =
  'event: text\ndata: {"text":"Deribit is silent."}\n\nevent: ended\ndata: {"ending":"Answered","tokensSpentToday":10}\n\n';

const streamed = (text: string) => new Response(text, { headers: { "Content-Type": "text/event-stream" } });

const january = { underlyingSymbol: "BTC", expiryDate: "2027-01-29" };

const neverAnswering: Answering = (signal) =>
  new Promise<Response>((_, reject) => {
    signal?.addEventListener("abort", () => reject(signal.reason));
  });

function assistantWatching(
  look: Answering,
  { secondsBetweenLooks = 15, tokensSpentToday = 0, chains = [january] } = {},
) {
  const sent: { path: string; body: unknown; signal: AbortSignal | null | undefined }[] = [];
  vi.stubGlobal("fetch", async (path: string, init?: RequestInit) => {
    if (path.endsWith("/actions")) {
      return new Response(null, { status: 404 });
    }
    if (init?.method !== "POST") {
      return Response.json({ isOn: true, tokensSpentToday, dailyTokens: 500_000, secondsBetweenLooks });
    }
    sent.push({ path, body: JSON.parse(String(init.body)), signal: init.signal });
    return path.endsWith("/looks") ? look(init.signal) : streamed(answered);
  });
  const { unmount } = render(
    <QueryClientProvider client={new QueryClient()}>
      <DeskAssistant chains={chains} />
    </QueryClientProvider>,
  );
  return { unmount, sent, looks: () => sent.filter(({ path }) => path === "/api/trader-agent/assistant/looks") };
}

const watch = () => screen.findByRole("checkbox", { name: i18next.t("assistant.watch.label") });
const conversation = () => screen.getByRole("log");
const toldEvents = () =>
  `${i18next.t("assistant.watch.events.VenueWentSilent")} · ${i18next.t("assistant.watch.events.RequestOpened")}`;

function ask(question: string) {
  fireEvent.change(screen.getByRole("textbox"), { target: { value: question } });
  fireEvent.click(screen.getByRole("button", { name: i18next.t("assistant.ask") }));
}

describe("the assistant watching the desk", () => {
  beforeEach(() => {
    window.localStorage.removeItem(deskWatchStorageKey);
    window.localStorage.setItem(
      chainLayoutStorageKey,
      JSON.stringify({ ...defaultChainLayout, signalThresholdInTicks: 5 }),
    );
  });
  afterEach(() => {
    window.localStorage.removeItem(chainLayoutStorageKey);
    vi.unstubAllGlobals();
  });

  it("looks at nothing until the trader asks to be told, and keeps that choice", async () => {
    const gateway = assistantWatching(() => streamed(""));
    expect(await watch()).not.toBeChecked();
    expect(gateway.looks()).toHaveLength(0);

    fireEvent.click(await watch());
    await waitFor(() => expect(gateway.looks()).toHaveLength(1));
    expect(gateway.looks()[0]?.body).toEqual({
      language: i18next.language,
      chains: [january],
      signalThresholdInTicks: 5,
    });
    gateway.unmount();

    const reopened = assistantWatching(() => streamed(""));
    expect(await watch()).toBeChecked();
    await waitFor(() => expect(reopened.looks()).toHaveLength(1));
    fireEvent.click(await watch());
    expect(window.localStorage.getItem(deskWatchStorageKey)).toBe("off");
  });

  it("follows the trader to another chain at the next look, without looking at once", async () => {
    const clock = vi.spyOn(window, "setInterval");
    const look = vi.fn().mockResolvedValue(undefined);
    const march = { underlyingSymbol: "ETH", expiryDate: "2027-03-26" };
    const watching = (chains: (typeof january)[]) => (
      <DeskWatch look={look} chains={chains} secondsBetweenLooks={15} hasTokensLeft />
    );
    window.localStorage.setItem(deskWatchStorageKey, "on");
    const { rerender } = render(watching([january]));
    const lookAgain = clock.mock.calls.find(([, milliseconds]) => milliseconds === 15_000)?.[0] as () => void;

    rerender(watching([march, january]));
    expect(look).toHaveBeenCalledTimes(1);
    act(lookAgain);

    expect(look.mock.calls.map(([focus]) => focus.chains)).toEqual([[january], [march, january]]);
    clock.mockRestore();
  });

  it("tells what happened, then what the assistant says of it", async () => {
    assistantWatching(() => streamed(seen + answered));

    fireEvent.click(await watch());

    expect(await within(conversation()).findByText("Deribit is silent.")).toBeInTheDocument();
    expect(within(conversation()).getByText(toldEvents())).toBeInTheDocument();
    await waitFor(() => expect(conversation()).toHaveAttribute("aria-busy", "false"));
    expect(within(conversation()).getByRole("listitem")).toHaveTextContent(`${toldEvents()}Deribit is silent.`);
  });

  it.each([
    ["finds nothing new", () => streamed("")],
    ["is refused", () => new Response(null, { status: 503 })],
  ])("writes nothing when a look %s, and looks again later", async (_, look) => {
    vi.useFakeTimers({ toFake: ["setInterval", "clearInterval"] });
    try {
      window.localStorage.setItem(deskWatchStorageKey, "on");
      const gateway = assistantWatching(look);
      await waitFor(() => expect(gateway.looks()).toHaveLength(1));
      await act(async () => undefined);
      expect(within(conversation()).queryByRole("listitem")).not.toBeInTheDocument();

      await act(async () => vi.advanceTimersByTime(14_999));
      expect(gateway.looks()).toHaveLength(1);
      await act(async () => vi.advanceTimersByTime(1));
      expect(gateway.looks()).toHaveLength(2);
    } finally {
      vi.useRealTimers();
    }
  });

  it("says so when an answer it began breaks off", async () => {
    assistantWatching(() => streamed(seen));

    fireEvent.click(await watch());

    expect(await screen.findByText(i18next.t("assistant.endings.Unreachable"))).toBeInTheDocument();
  });

  it("lets a question of the trader go before a look that has seen nothing yet", async () => {
    const gateway = assistantWatching(neverAnswering);
    fireEvent.click(await watch());
    await waitFor(() => expect(gateway.looks()).toHaveLength(1));

    ask("why?");

    expect(await within(conversation()).findByText("Deribit is silent.")).toBeInTheDocument();
    expect(gateway.looks()[0]?.signal?.aborted).toBe(true);
    expect(within(conversation()).getAllByRole("listitem")).toHaveLength(1);
  });

  it("stops looking when the panel is closed", async () => {
    const gateway = assistantWatching(neverAnswering);
    fireEvent.click(await watch());
    await waitFor(() => expect(gateway.looks()).toHaveLength(1));

    gateway.unmount();

    expect(gateway.looks()[0]?.signal?.aborted).toBe(true);
  });

  it("looks no more once the tokens of the day are spent", async () => {
    window.localStorage.setItem(deskWatchStorageKey, "on");
    const gateway = assistantWatching(() => streamed(""), { tokensSpentToday: 500_000 });

    expect(await watch()).toBeChecked();
    expect(gateway.looks()).toHaveLength(0);
  });

  it("offers nothing where the desk does not open the watch", async () => {
    assistantWatching(() => streamed(""), { secondsBetweenLooks: 0 });

    expect(await screen.findByText(/500/)).toBeInTheDocument();
    expect(screen.queryByRole("checkbox")).not.toBeInTheDocument();
  });
});
