import type { TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import { type ChainSelection, useOptionChainStream } from "@pricing/desk-kit/chains/useOptionChainStream";
import { type ReactNode, useCallback, useEffect, useMemo, useState } from "react";
import { type DeskPosition, groupedByChain, isExpiredPosition, type PositionGroup } from "./positionMarks";

function ChainFeed({
  underlyingSymbol,
  expiryDate,
  onBoard,
}: Readonly<ChainSelection & { onBoard: (expiryDate: string, board: TraderBoard) => void }>) {
  const chain = useMemo(() => ({ underlyingSymbol, expiryDate }), [underlyingSymbol, expiryDate]);
  const { board } = useOptionChainStream(chain);
  useEffect(() => {
    if (board) {
      onBoard(expiryDate, board);
    }
  }, [board, expiryDate, onBoard]);
  return null;
}

export type ChainOfTheBook = PositionGroup & { board: TraderBoard };

export function useChainsOfTheBook(
  underlyingSymbol: string,
  positions: readonly DeskPosition[],
  now: number,
): { held: PositionGroup[]; valued: ChainOfTheBook[]; feeds: ReactNode } {
  const [boards, setBoards] = useState<Record<string, TraderBoard>>({});
  const onBoard = useCallback(
    (expiryDate: string, board: TraderBoard) =>
      setBoards((known) => (known[expiryDate] === board ? known : { ...known, [expiryDate]: board })),
    [],
  );
  const held = groupedByChain(
    positions
      .filter(
        (position) =>
          position.underlyingSymbol === underlyingSymbol &&
          position.netQuantity !== 0 &&
          !isExpiredPosition(position, now),
      )
      .toSorted((left, right) => left.expiryDate.localeCompare(right.expiryDate)),
  );
  return {
    held,
    valued: held.flatMap((group) => {
      const board = boards[group.expiryDate];
      return board?.UnderlyingSymbol === underlyingSymbol ? [{ ...group, board }] : [];
    }),
    feeds: held.map((group) => (
      <ChainFeed
        key={group.expiryDate}
        underlyingSymbol={underlyingSymbol}
        expiryDate={group.expiryDate}
        onBoard={onBoard}
      />
    )),
  };
}
