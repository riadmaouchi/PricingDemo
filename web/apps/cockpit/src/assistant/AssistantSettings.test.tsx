import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import i18next from "i18next";
import { afterEach, describe, expect, it, vi } from "vitest";
import type { ActionSetting, SentSetting } from "./chosenSettings";
import { DeskAssistant } from "./DeskAssistant";
import { actionSetting } from "./proposalDecisions.testkit";

const actionsPath = "/api/trader-agent/assistant/actions";
const widening = actionSetting({ action: "WidenSpread", bound: 2, mostAutonomy: "Bounded", mostBound: 3 });
const text = (key: "title" | "save" | "refused") => i18next.t(`assistant.settings.${key}`);
const nameOf = (action: "PullPrice" | "WidenSpread") => i18next.t(`assistant.settings.actions.${action}`);
const limit = () => screen.queryByLabelText(i18next.t("assistant.settings.bound", { most: "3" }));
const save = () => screen.getByRole("button", { name: text("save"), hidden: true });

function deskKeeping(initial: ActionSetting[], isRefusing = false) {
  let settings = initial;
  const sent: { path: string; body: { settings: SentSetting[] } }[] = [];
  vi.stubGlobal("fetch", async (path: string, init?: RequestInit) => {
    if (init?.method === "PUT") {
      const body = JSON.parse(String(init.body)) as { settings: SentSetting[] };
      sent.push({ path, body });
      if (isRefusing) {
        return new Response(null, { status: 400 });
      }
      settings = settings.map((kept) => ({ ...kept, ...body.settings.find(({ action }) => action === kept.action) }));
      return new Response(null, { status: 204 });
    }
    const offeredActions = settings.filter(({ autonomy }) => autonomy !== "Off").map(({ action }) => action);
    return Response.json(
      path === actionsPath
        ? { isSwitchedOff: false, offeredActions, settings, proposals: [] }
        : { isOn: true, tokensSpentToday: 0, dailyTokens: 500_000 },
    );
  });
  render(
    <QueryClientProvider client={new QueryClient()}>
      <DeskAssistant />
    </QueryClientProvider>,
  );
  return sent;
}

const autonomyOf = (action: "PullPrice" | "WidenSpread") => screen.findByLabelText<HTMLSelectElement>(nameOf(action));

describe("AssistantSettings", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("shows each action the desk opened with what the trader chose, and nothing to save yet", async () => {
    deskKeeping([actionSetting(), widening]);

    const pulling = await autonomyOf("PullPrice");
    expect(pulling).toHaveValue("Propose");
    expect(within(pulling).getAllByRole("option", { hidden: true })).toHaveLength(3);
    expect(screen.getByText(text("title"))).toBeInTheDocument();
    expect(limit()).not.toBeInTheDocument();
    expect(save()).toBeDisabled();
    expect(screen.queryByText(text("refused"))).not.toBeInTheDocument();
  });

  it("saves an action allowed alone up to a limit, then has nothing left to save", async () => {
    const sent = deskKeeping([actionSetting(), widening]);

    fireEvent.change(await autonomyOf("WidenSpread"), { target: { value: "Bounded" } });
    expect(limit()).toHaveValue("2");
    fireEvent.change(limit() as HTMLElement, { target: { value: "1" } });
    fireEvent.click(save());

    await waitFor(() => expect(save()).toBeDisabled());
    expect(sent).toEqual([
      {
        path: `${actionsPath}/settings`,
        body: {
          settings: [
            { action: "PullPrice", autonomy: "Propose", bound: 0 },
            { action: "WidenSpread", autonomy: "Bounded", bound: 1 },
          ],
        },
      },
    ]);
    await waitFor(() => expect(limit()).toHaveValue("1"));
  });

  it("refuses a limit beyond the one of the desk before sending it", async () => {
    const sent = deskKeeping([widening]);

    fireEvent.change(await autonomyOf("WidenSpread"), { target: { value: "Bounded" } });
    expect(limit()).toHaveAttribute("aria-invalid", "false");
    fireEvent.change(limit() as HTMLElement, { target: { value: "4" } });

    expect(limit()).toHaveAttribute("aria-invalid", "true");
    expect(save()).toBeDisabled();
    fireEvent.submit(save().closest("form") as HTMLFormElement);
    expect(sent).toEqual([]);
  });

  it("keeps the settings at hand once every action is turned off, to turn them on again", async () => {
    deskKeeping([actionSetting()]);

    fireEvent.change(await autonomyOf("PullPrice"), { target: { value: "Off" } });
    fireEvent.click(save());

    await waitFor(() => expect(screen.getByRole("log")).toHaveTextContent(i18next.t("assistant.empty")));
    expect(await autonomyOf("PullPrice")).toHaveValue("Off");
  });

  it("tells when the desk refused the settings and keeps what was chosen", async () => {
    deskKeeping([actionSetting()], true);

    fireEvent.change(await autonomyOf("PullPrice"), { target: { value: "Auto" } });
    fireEvent.click(save());

    expect(await screen.findByText(text("refused"))).toHaveAttribute("role", "alert");
    expect(await autonomyOf("PullPrice")).toHaveValue("Auto");
    expect(save()).toBeEnabled();
  });
});
