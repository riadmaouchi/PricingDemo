import { useDeskClock } from "@pricing/desk-kit/shell/deskClock";
import { type RefObject, useEffect, useRef } from "react";
import { noShortcutPending, readShortcut } from "./deskShortcuts";
import { holdKey, isKeyHeld } from "./keysInUse";
import type { DeskView } from "./TopBar";

type DeskShortcutAnswers = {
  onView: (view: DeskView) => void;
  onPalette: (isOpen: true) => void;
  onShortcuts: (areShown: true) => void;
};

export function useDeskShortcuts({
  onView,
  onPalette,
  onShortcuts,
}: DeskShortcutAnswers): RefObject<readonly DeskView[]> {
  const clock = useDeskClock();
  const shortcutViews = useRef<readonly DeskView[]>([]);
  useEffect(() => {
    let state = noShortcutPending;
    const followShortcuts = (event: KeyboardEvent) => {
      if (isKeyHeld(event)) {
        return;
      }
      const read = readShortcut(state, event, clock.now(), shortcutViews.current);
      state = read.state;
      if (read.command === null) {
        return;
      }
      event.preventDefault();
      holdKey(event);
      if (read.command.kind === "palette") {
        onPalette(true);
      } else if (read.command.kind === "shortcuts") {
        onShortcuts(true);
      } else {
        onView(read.command.view);
      }
    };
    document.addEventListener("keydown", followShortcuts, true);
    return () => document.removeEventListener("keydown", followShortcuts, true);
  }, [clock, onView, onPalette, onShortcuts]);
  return shortcutViews;
}
