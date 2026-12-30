import { useEffect, useRef } from "react";
import type { TicketKeyAction } from "./blotterKeys";

export type KeyCommand = { action: TicketKeyAction; sequence: number };

export function useKeyCommand(keyCommand: KeyCommand | null, apply: (action: TicketKeyAction) => void) {
  const latestApply = useRef(apply);
  latestApply.current = apply;
  const applied = useRef(keyCommand?.sequence ?? 0);
  useEffect(() => {
    if (keyCommand !== null && keyCommand.sequence > applied.current) {
      applied.current = keyCommand.sequence;
      latestApply.current(keyCommand.action);
    }
  }, [keyCommand]);
}
