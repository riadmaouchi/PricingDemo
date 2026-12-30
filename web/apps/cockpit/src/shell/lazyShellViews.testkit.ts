import { act } from "@testing-library/react";

export const longestFirstLoadInMilliseconds = 60_000;

export async function loadTheLazyViewsOfTheShell(): Promise<void> {
  await Promise.all([
    import("@/components/ui/sonner"),
    import("@pricing/desk-kit/chains/UnderlyingPicker"),
    import("@pricing/desk-kit/workspaces/WorkspaceHost"),
    import("../assistant/DeskAssistant"),
    import("../interop/DeskInterop"),
    import("../news/ExpiryEvents"),
    import("../news/MarketNewsView"),
    import("../workspaces/SmileWidget"),
    import("./ChainWorkspace"),
    import("./CommandPalette"),
    import("./DeskCompanion"),
    import("./KeepOnTopButton"),
    import("./PanelWindowOpener"),
    import("./ShortcutSheet"),
  ]);
}

const turnsWithoutChangeOnceSettled = 5;

export async function screenSettled(): Promise<void> {
  let shown = document.body.innerHTML;
  let turnsWithoutChange = 0;
  while (turnsWithoutChange < turnsWithoutChangeOnceSettled) {
    await act(async () => {
      await new Promise((resolve) => setTimeout(resolve));
    });
    turnsWithoutChange = document.body.innerHTML === shown ? turnsWithoutChange + 1 : 0;
    shown = document.body.innerHTML;
  }
}
