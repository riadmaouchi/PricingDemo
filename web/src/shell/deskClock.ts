import { createContext, useContext } from "react";

export type DeskClock = { now: () => number };

export const systemClock: DeskClock = { now: () => Date.now() };

export const DeskClockContext = createContext<DeskClock>(systemClock);

export function useDeskClock(): DeskClock {
  return useContext(DeskClockContext);
}
