import type { TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import type { DeskQuotingMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { Maximize2Icon } from "lucide-react";
import { lazy, Suspense, useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "wouter";
import { LoadingState } from "@/components/kit/LoadingState";
import { Button } from "@/components/ui/button";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { BookGreeks, deltaLimitOf } from "../positions/BookGreeks";
import { BookResult } from "../positions/BookResult";
import { NearExpiries } from "../positions/NearExpiries";
import { KeyHint } from "../quotes/KeyHint";
import { fullSheetPath } from "../sheets/packageForTheTicket";
import type { SheetRow } from "../sheets/pricingSheet";
import { UnderlyingHedges } from "./UnderlyingHedges";
import { UnderlyingPositions } from "./UnderlyingPositions";
import "./UnderlyingBook.css";

addCockpitViewMessages();

const PricingSheetView = lazy(() =>
  import("../sheets/PricingSheetView").then((module) => ({ default: module.PricingSheetView })),
);

const parts = ["positions", "greeks", "expiries", "result", "hedges", "sheet"] as const;

const nothingToAdd: readonly SheetRow[] = [];

type BookPart = (typeof parts)[number];

type UnderlyingBookProps = {
  underlyingSymbol: string;
  board: TraderBoard | null;
  desk: DeskQuotingMessage | null;
  onHedged: () => void;
  chosenOptionIds: readonly string[];
  hedgeCalls?: number;
  rowsToAdd?: readonly SheetRow[];
  onAdded?: () => void;
  onCalculate: (rows: SheetRow[]) => void;
};

export function UnderlyingBook({
  underlyingSymbol,
  board,
  desk,
  onHedged,
  chosenOptionIds,
  hedgeCalls = 0,
  rowsToAdd = nothingToAdd,
  onAdded,
  onCalculate,
}: Readonly<UnderlyingBookProps>) {
  const { t } = useTranslation();
  const [part, setPart] = useState<BookPart>("positions");
  useEffect(() => {
    if (hedgeCalls > 0) {
      setPart("hedges");
    }
  }, [hedgeCalls]);
  useEffect(() => {
    if (rowsToAdd.length > 0) {
      setPart("sheet");
    }
  }, [rowsToAdd]);
  return (
    <section className="underlying-book" aria-label={t("station.book", { underlying: underlyingSymbol })}>
      <div className="underlying-book-header">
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
        {part === "sheet" && (
          <Button asChild size="sm" variant="ghost">
            <Link href={fullSheetPath}>
              <Maximize2Icon /> {t("station.fullSheet")}
            </Link>
          </Button>
        )}
      </div>
      {part === "positions" && (
        <UnderlyingPositions underlyingSymbol={underlyingSymbol} board={board} chosenOptionIds={chosenOptionIds} />
      )}
      {part === "greeks" && <BookGreeks underlyingSymbol={underlyingSymbol} deltaLimit={deltaLimitOf(desk)} />}
      {part === "expiries" && <NearExpiries underlyingSymbol={underlyingSymbol} />}
      {part === "result" && <BookResult underlyingSymbol={underlyingSymbol} />}
      {part === "hedges" && desk && (
        <UnderlyingHedges underlyingSymbol={underlyingSymbol} desk={desk} onHedged={onHedged} hedgeCalls={hedgeCalls} />
      )}
      {part === "sheet" && (
        <Suspense fallback={<LoadingState label={t("sheets.title")} />}>
          <PricingSheetView isUnderTheChain rowsToAdd={rowsToAdd} onAdded={onAdded} onCalculate={onCalculate} />
        </Suspense>
      )}
    </section>
  );
}
