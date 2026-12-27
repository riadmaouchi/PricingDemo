import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor } from "@testing-library/react";
import { userEvent } from "vitest/browser";
import type { ActionSetting, SentSetting } from "../apps/cockpit/src/assistant/chosenSettings";
import { DeskAssistant } from "../apps/cockpit/src/assistant/DeskAssistant";
import { actionSetting } from "../apps/cockpit/src/assistant/proposalDecisions.testkit";

const narrowestPanel = 320;

function assistantKeeping(initial: ActionSetting[]) {
  let settings = initial;
  const sent: SentSetting[][] = [];
  vi.stubGlobal("fetch", async (address: string, init?: RequestInit) => {
    if (init?.method === "PUT") {
      const chosen = (JSON.parse(String(init.body)) as { settings: SentSetting[] }).settings;
      sent.push(chosen);
      settings = settings.map((kept) => ({ ...kept, ...chosen.find(({ action }) => action === kept.action) }));
      return new Response(null, { status: 204 });
    }
    return Response.json(
      address.endsWith("/actions")
        ? {
            isSwitchedOff: false,
            offeredActions: settings.map(({ action }) => action),
            settings,
            proposals: [],
          }
        : { isOn: true, tokensSpentToday: 0, dailyTokens: 500_000, secondsBetweenLooks: 0 },
    );
  });
  render(
    <QueryClientProvider client={new QueryClient()}>
      <div data-testid="panel" style={{ width: narrowestPanel, height: 640, overflow: "auto" }}>
        <DeskAssistant />
      </div>
    </QueryClientProvider>,
  );
  return sent;
}

const opensTheSettings = async () => userEvent.click(await screen.findByText("What the assistant may do"));

describe("the settings of the assistant in a real browser", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("stay folded until the trader opens them, and fit in the narrowest panel", async () => {
    assistantKeeping([
      actionSetting(),
      actionSetting({ action: "WidenSpread", autonomy: "Bounded", bound: 2, mostAutonomy: "Bounded", mostBound: 3 }),
    ]);
    await screen.findByText("What the assistant may do");
    expect((await screen.findAllByRole("combobox")).some((choice) => choice.checkVisibility())).toBe(false);

    await opensTheSettings();

    const choices = screen.getAllByRole("combobox");
    expect(choices).toHaveLength(2);
    expect(choices.every((choice) => choice.checkVisibility())).toBe(true);
    const panel = screen.getByTestId("panel");
    expect(panel.scrollWidth).toBeLessThanOrEqual(panel.clientWidth);
  });

  it("are chosen and saved with the keyboard alone", async () => {
    const sent = assistantKeeping([
      actionSetting({ action: "WidenSpread", bound: 2, mostAutonomy: "Bounded", mostBound: 3 }),
    ]);
    await opensTheSettings();
    const autonomy = await screen.findByRole("combobox");
    await userEvent.selectOptions(autonomy, "Bounded");

    await userEvent.fill(screen.getByRole("textbox", { name: /3/ }), "1.5");
    await userEvent.keyboard("{Enter}");

    await waitFor(() => expect(sent).toHaveLength(1));
    expect(sent[0]).toEqual([expect.objectContaining({ action: "WidenSpread", autonomy: "Bounded", bound: 1.5 })]);
    await waitFor(() => expect(screen.getByRole("button", { name: "Save" })).toBeDisabled());
    expect(screen.getByRole("textbox", { name: /3/ })).toHaveValue("1.5");
  });
});
