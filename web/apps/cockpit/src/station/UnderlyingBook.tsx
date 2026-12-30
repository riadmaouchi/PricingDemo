import type { TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import type { DeskQuotingMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { useDeskClock } from "@pricing/desk-kit/shell/deskClock";
import { CloudOffIcon } from "lucide-react";
import { useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { EmptyState } from "@/components/kit/EmptyState";
import { LoadingState } from "@/components/kit/LoadingState";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { PositionsTable } from "../positions/PositionsTable";
import { positionSectionsOf } from "../positions/positionMarks";
import { positionsRefreshInMilliseconds, useDeskPositions } from "../positions/useDeskPositions";
import { HedgeFees } from "../quotes/HedgeFees";
import { HedgeOrders } from "../quotes/HedgeOrders";
import { HedgeProposal } from "../quotes/HedgeProposal";
import { HedgeRouting } from "../quotes/HedgeRouting";
import { KeyHint } from "../quotes/KeyHint";
import "./UnderlyingBook.css";

addCockpitViewMessages();

const parts = ["positions", "hedges"] as const;

type BookPart = (typeof parts)[number];

function UnderlyingPositions({
  underlyingSymbol,
  board,
  chosenOptionIds,
}: Readonly<{ underlyingSymbol: string; board: TraderBoard | null; chosenOptionIds: readonly string[] }>) {
  const { t } = useTranslation();
  const table = useRef<HTMLDivElement>(null);
  const chosenKey = chosenOptionIds.join(",");
  useEffect(() => {
    if (chosenKey !== "") {
      table.current?.querySelector('[aria-current="true"]')?.scrollIntoView({ block: "nearest" });
    }
  }, [chosenKey]);
  const now = useDeskClock().now();
  const { data, isError, isLoading } = useDeskPositions();
  if (isError) {
    return (
      <EmptyState
        tone="error"
        icon={<CloudOffIcon size={18} />}
        title={t("positions.unavailable")}
        hint={t("positions.unavailableHint", { seconds: positionsRefreshInMilliseconds / 1_000 })}
      />
    );
  }
  if (isLoading) {
    return <LoadingState label={t("positions.loading")} />;
  }
  const { open } = positionSectionsOf(
    (data ?? []).filter((position) => position.underlyingSymbol === underlyingSymbol),
    now,
  );
  return open.length === 0 ? (
    <p className="panel-hint">{t("station.noPosition", { underlying: underlyingSymbol })}</p>
  ) : (
    <div ref={table}>
      <PositionsTable
        title={t("positions.openSection")}
        positions={open}
        board={board}
        now={now}
        chosenOptionIds={chosenOptionIds}
      />
    </div>
  );
}

function UnderlyingHedges({
  underlyingSymbol,
  desk,
  onHedged,
  hedgeCalls,
}: Readonly<{ underlyingSymbol: string; desk: DeskQuotingMessage; onHedged: () => void; hedgeCalls: number }>) {
  const { t } = useTranslation();
  const isOfTheUnderlying = (line: { UnderlyingSymbol: string }) => line.UnderlyingSymbol === underlyingSymbol;
  const exposure = desk.Exposure.find(isOfTheUnderlying);
  const hedges = (desk.Hedges ?? []).filter(isOfTheUnderlying);
  return (
    <div className="underlying-hedges">
      {exposure ? (
        <HedgeProposal
          key={underlyingSymbol}
          underlyingSymbol={underlyingSymbol}
          dollarDelta={Number(exposure.DollarDelta)}
          onHedged={onHedged}
          focusCalls={hedgeCalls}
        />
      ) : (
        <p className="panel-hint">{t("station.nothingToHedge", { underlying: underlyingSymbol })}</p>
      )}
      <HedgeOrders underlyingSymbol={underlyingSymbol} />
      <HedgeRouting hedges={hedges} awaited={(desk.AwaitedHedges ?? []).filter(isOfTheUnderlying)} />
      <HedgeFees hedges={hedges} />
    </div>
  );
}

type UnderlyingBookProps = {
  underlyingSymbol: string;
  board: TraderBoard | null;
  desk: DeskQuotingMessage | null;
  onHedged: () => void;
  chosenOptionIds: readonly string[];
  hedgeCalls?: number;
};

export function UnderlyingBook({
  underlyingSymbol,
  board,
  desk,
  onHedged,
  chosenOptionIds,
  hedgeCalls = 0,
}: Readonly<UnderlyingBookProps>) {
  const { t } = useTranslation();
  const [part, setPart] = useState<BookPart>("positions");
  useEffect(() => {
    if (hedgeCalls > 0) {
      setPart("hedges");
    }
  }, [hedgeCalls]);
  return (
    <section className="underlying-book" aria-label={t("station.book", { underlying: underlyingSymbol })}>
      <ToggleGroup
        type="single"
        value={part}
        onValueChange={(value) => {
          if (value) {
            setPart(value as BookPart);
          }
        }}
        aria-label={t("station.bookParts")}
        className="inspector-tabs underlying-book-parts"
      >
        {parts.map((offered) => (
          <ToggleGroupItem key={offered} value={offered} className="inspector-tab">
            {t(`station.${offered}`, { underlying: underlyingSymbol })} {offered === "hedges" && <KeyHint keys="H" />}
          </ToggleGroupItem>
        ))}
      </ToggleGroup>
      {part === "positions" && (
        <UnderlyingPositions underlyingSymbol={underlyingSymbol} board={board} chosenOptionIds={chosenOptionIds} />
      )}
      {part === "hedges" && desk && (
        <UnderlyingHedges underlyingSymbol={underlyingSymbol} desk={desk} onHedged={onHedged} hedgeCalls={hedgeCalls} />
      )}
    </section>
  );
}
