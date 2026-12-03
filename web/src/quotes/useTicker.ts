import { useEffect, useState } from "react";
import { useDeskClock } from "../shell/deskClock";

export function useTicker(isTicking: boolean, intervalInMilliseconds: number): number {
  const clock = useDeskClock();
  const [now, setNow] = useState(() => clock.now());
  useEffect(() => {
    if (!isTicking) {
      return;
    }
    setNow(clock.now());
    const timer = setInterval(() => setNow(clock.now()), intervalInMilliseconds);
    return () => clearInterval(timer);
  }, [clock, isTicking, intervalInMilliseconds]);
  return now;
}

export function reasonOf(error: unknown): string {
  const message = error instanceof Error ? error.message : String(error);
  return message.replace(/^.*HubException: /, "");
}
