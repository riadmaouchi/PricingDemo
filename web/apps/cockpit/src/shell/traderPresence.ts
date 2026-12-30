import { useDeskClock } from "@pricing/desk-kit/shell/deskClock";
import { useEffect, useRef } from "react";
import { rememberPresence } from "./deskSession";

export const presenceReportIntervalInMilliseconds = 15_000;
export const recentInteractionInMilliseconds = 60_000;

const interactions = ["pointerdown", "keydown", "wheel", "touchstart"] as const;

export function isTraderPresent(lastInteraction: number, now: number, isVisible: boolean): boolean {
  return isVisible && now - lastInteraction <= recentInteractionInMilliseconds;
}

export function useTraderPresence(
  report: () => Promise<void>,
  intervalInMilliseconds = presenceReportIntervalInMilliseconds,
) {
  const clock = useDeskClock();
  const lastInteraction = useRef(clock.now());
  useEffect(() => {
    const interacted = () => {
      lastInteraction.current = clock.now();
    };
    for (const interaction of interactions) {
      window.addEventListener(interaction, interacted, { passive: true });
    }
    const reportWhenPresent = () => {
      if (isTraderPresent(lastInteraction.current, clock.now(), document.visibilityState === "visible")) {
        rememberPresence(clock.now());
        void report().catch(() => {});
      }
    };
    reportWhenPresent();
    const timer = window.setInterval(reportWhenPresent, intervalInMilliseconds);
    return () => {
      window.clearInterval(timer);
      for (const interaction of interactions) {
        window.removeEventListener(interaction, interacted);
      }
    };
  }, [clock, report, intervalInMilliseconds]);
}
