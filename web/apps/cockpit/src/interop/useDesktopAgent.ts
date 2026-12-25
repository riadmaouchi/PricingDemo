import type { DesktopAgent } from "@finos/fdc3-standard";
import { useSyncExternalStore } from "react";

const agentReadyEvent = "fdc3Ready";

function followTheAgent(onChange: () => void) {
  window.addEventListener(agentReadyEvent, onChange);
  return () => window.removeEventListener(agentReadyEvent, onChange);
}

const agentOfTheDesktop = (): DesktopAgent | null => window.fdc3 ?? null;

export function useDesktopAgent(): DesktopAgent | null {
  return useSyncExternalStore(followTheAgent, agentOfTheDesktop);
}
