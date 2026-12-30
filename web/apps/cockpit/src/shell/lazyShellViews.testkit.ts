export const longestFirstLoadInMilliseconds = 60_000;

export async function loadTheLazyViewsOfTheShell(): Promise<void> {
  await Promise.all([
    import("@/components/ui/sonner"),
    import("@pricing/desk-kit/chains/UnderlyingPicker"),
    import("@pricing/desk-kit/workspaces/WorkspaceHost"),
    import("../assistant/DeskAssistant"),
    import("../interop/DeskInterop"),
    import("../news/ExpiryEvents"),
    import("../workspaces/SmileWidget"),
    import("./ChainWorkspace"),
    import("./CommandPalette"),
    import("./KeepOnTopButton"),
    import("./PanelWindowOpener"),
    import("./ShortcutSheet"),
  ]);
}
