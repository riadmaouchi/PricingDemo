import { expiresAt } from "@pricing/desk-kit/chains/expiryCalendar";
import type { DeskQuotingMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { nearExpiryHorizonInDays } from "../positions/expiryWatch";
import type { DeskPosition } from "../positions/positionMarks";
import { limitUsagesOf } from "../quotes/limitUsage";

export const handoverNotesPath = "/bff/handover-notes";
export const handoverNotesQueryKey = ["handover-notes"] as const;

export type HandoverLineKind = "Position" | "Request" | "ClientOrder" | "HedgeOrder";

export type HandoverLine = { kind: HandoverLineKind; subject: string; detail: string };

export type HandoverNote = {
  id: string;
  writtenBy: string;
  writtenAt: string;
  text: string;
  lines: HandoverLine[];
};

export const longestHandoverText = 2_000;
export const mostHandoverLines = 50;
const longestLine = 200;
const mostSensitivePositions = 10;
const dayInMilliseconds = 86_400_000;

export type SensitivePosition = { position: DeskPosition; reason: "nearExpiry" | "deltaLimit" };

export function sensitivePositionsOf(
  positions: readonly DeskPosition[],
  desk: DeskQuotingMessage,
  now: number,
): SensitivePosition[] {
  const underlyingsNearTheirLimit = new Set(
    limitUsagesOf(desk)
      .filter((usage) => usage.label === "delta" && usage.level !== "comfortable")
      .map((usage) => usage.underlyingSymbol),
  );
  const timeLeft = (position: DeskPosition) => expiresAt(position.underlyingSymbol, position.expiryDate) - now;
  return positions
    .filter((position) => position.netQuantity !== 0 && timeLeft(position) > 0)
    .toSorted(
      (left, right) => timeLeft(left) - timeLeft(right) || Math.abs(right.netQuantity) - Math.abs(left.netQuantity),
    )
    .flatMap((position): SensitivePosition[] => {
      if (timeLeft(position) <= nearExpiryHorizonInDays * dayInMilliseconds) {
        return [{ position, reason: "nearExpiry" }];
      }
      return underlyingsNearTheirLimit.has(position.underlyingSymbol) ? [{ position, reason: "deltaLimit" }] : [];
    })
    .slice(0, mostSensitivePositions);
}

export type ProposedLine = HandoverLine & { key: string };

export function draftOf(id: string, text: string, proposed: readonly ProposedLine[], leftOut: ReadonlySet<string>) {
  const short = (words: string) => words.slice(0, longestLine);
  return {
    id,
    text: text.trim(),
    lines: proposed
      .filter(({ key }) => !leftOut.has(key))
      .slice(0, mostHandoverLines)
      .map(({ kind, subject, detail }) => ({ kind, subject: short(subject), detail: short(detail) })),
  };
}

export function saysSomething(draft: { text: string; lines: readonly unknown[] }): boolean {
  return draft.text.length > 0 || draft.lines.length > 0;
}
