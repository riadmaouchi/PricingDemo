export type DeskSession = { presentAt: number; previousEndedAt: number | null };

export const deskSessionKey = "pricing-desk.session";
export const absenceEndingASessionInMilliseconds = 3_600_000;

export function readDeskSession(kept: string | null): DeskSession | null {
  try {
    const { presentAt, previousEndedAt } = JSON.parse(kept ?? "null") as Partial<DeskSession>;
    return typeof presentAt === "number" && (previousEndedAt === null || typeof previousEndedAt === "number")
      ? { presentAt, previousEndedAt }
      : null;
  } catch {
    return null;
  }
}

const hasEnded = (session: DeskSession, now: number) => now - session.presentAt > absenceEndingASessionInMilliseconds;

export function presentIn(session: DeskSession | null, now: number): DeskSession {
  if (session === null) {
    return { presentAt: now, previousEndedAt: null };
  }
  return { presentAt: now, previousEndedAt: hasEnded(session, now) ? session.presentAt : session.previousEndedAt };
}

export function endOfThePreviousSession(session: DeskSession | null, now: number): number | null {
  return session !== null && hasEnded(session, now) ? session.presentAt : (session?.previousEndedAt ?? null);
}

export function keptDeskSession(): DeskSession | null {
  try {
    return readDeskSession(window.localStorage.getItem(deskSessionKey));
  } catch {
    return null;
  }
}

export function rememberPresence(now: number): void {
  try {
    window.localStorage.setItem(deskSessionKey, JSON.stringify(presentIn(keptDeskSession(), now)));
  } catch {
    return;
  }
}
