import type { QuotedOptionRequest } from "../quotes/quoteStreams";
import type { ChainSide } from "./ChainGrid";
import type { StrikeRow } from "./strikeRows";
import type { TraderBoard } from "./traderBoard";

export function quoteRequestOf(
  board: TraderBoard,
  rows: readonly StrikeRow[],
  strike: number,
  side: ChainSide,
): QuotedOptionRequest | null {
  const row = rows.find((candidate) => candidate.strike === strike);
  const optionId = side === "call" ? row?.callOptionId : row?.putOptionId;
  if (!optionId) {
    return null;
  }
  return {
    optionId,
    underlyingSymbol: board.UnderlyingSymbol,
    expiryDate: board.ExpiryDate,
    strike,
    right: side === "call" ? "Call" : "Put",
    chainStrikes: rows.map((candidate) => ({
      strike: candidate.strike,
      callOptionId: candidate.callOptionId ?? null,
      putOptionId: candidate.putOptionId ?? null,
    })),
  };
}
