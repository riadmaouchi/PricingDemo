import { useEffect, useState } from "react";
import { useDeskClock } from "./deskClock";

export function useNow(refreshIntervalMilliseconds: number) {
  const clock = useDeskClock();
  const [now, setNow] = useState(() => clock.now());
  useEffect(() => {
    const timer = setInterval(() => setNow(clock.now()), refreshIntervalMilliseconds);
    return () => clearInterval(timer);
  }, [clock, refreshIntervalMilliseconds]);
  return now;
}
