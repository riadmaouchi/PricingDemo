import { buildStrikeRows, isBoardFrozenAt } from "@pricing/desk-kit/chains/strikeRows";
import type { TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import { useDeskFormatters, useDeskLanguage } from "@pricing/desk-kit/i18n/deskLanguage";
import { payoffMarketOf } from "@pricing/desk-kit/quotes/payoffAhead";
import { amountToWire } from "@pricing/desk-kit/quotes/quoteStreams";
import { useQuoteTickets } from "@pricing/desk-kit/quotes/quoteTickets";
import { useId, useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { addSimpleTradeMessages } from "../i18n/simpleTradeMessages";
import { ClientTicket } from "./ClientTicket";
import { HorizonChart } from "./HorizonChart";
import { deviationOf, onTheScale, priceScaleOf } from "./horizon";
import { describeSpotHistory, useSpotHistory } from "./spotHistory";
import {
  type IdeaName,
  type MarketView,
  marketViews,
  requestOf,
  type TradeIdea,
  targetsOf,
  tradeIdeasOf,
} from "./tradeIdeas";
import "./ClientTradePage.css";
import "./SimpleTrade.css";

addSimpleTradeMessages();

type SimpleTradeProps = {
  board: TraderBoard | null;
  now: number;
  canRequestPrices: boolean;
  readSpotHistory?: typeof describeSpotHistory;
};

export function SimpleTrade({ board, ...page }: Readonly<SimpleTradeProps>) {
  const { t } = useTranslation();
  return board ? (
    <ExpectationOnAChain key={`${board.UnderlyingSymbol}|${board.ExpiryDate}`} board={board} {...page} />
  ) : (
    <p className="panel-hint">{t("client.chain.waiting")}</p>
  );
}

function ExpectationOnAChain({
  board,
  now,
  canRequestPrices,
  readSpotHistory = describeSpotHistory,
}: Readonly<SimpleTradeProps & { board: TraderBoard }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const { language } = useDeskLanguage();
  const { open } = useQuoteTickets();
  const budgetId = useId();
  const [view, setView] = useState<MarketView>("up");
  const [chosenTarget, setChosenTarget] = useState<number | null>(null);
  const [typedBudget, setTypedBudget] = useState("1000");
  const [followed, setFollowed] = useState<IdeaName | null>(null);
  const history = useSpotHistory(board.UnderlyingSymbol, readSpotHistory).data?.Prices ?? [];
  const rows = useMemo(() => buildStrikeRows(board), [board]);
  const market = payoffMarketOf(board, now);
  if (!market) {
    return <p className="panel-hint">{t("client.chain.unreliable")}</p>;
  }
  const isReliable = !board.IsSpotStale && !isBoardFrozenAt(board, now);
  const scale = priceScaleOf(market, history);
  const likelyMove = deviationOf(market) * (view === "down" ? -1 : 1);
  const target = onTheScale(chosenTarget ?? market.spot * Math.exp(likelyMove), scale);
  const budget = Number(amountToWire(typedBudget, language) ?? Number.NaN);
  const ideas = tradeIdeasOf({ board, rows, market, view, target, budget });
  const drawn = ideas.find((idea) => idea.name === followed) ?? ideas[0];
  const expiry = formatters.expiry.format(new Date(`${board.ExpiryDate}T00:00:00Z`));
  const expect = (next: MarketView) => {
    setView(next);
    setChosenTarget(null);
  };
  const aimAt = (price: number) => {
    setChosenTarget(price);
    if (view !== "move") {
      setView(price < market.spot ? "down" : "up");
    }
  };
  const ask = (idea: TradeIdea) => {
    setFollowed(idea.name);
    const request = requestOf(idea, board, rows);
    if (request) {
      open(request);
    }
  };
  return (
    <div className="client-trading">
      <section className="simple-trade" aria-label={t("simpleTrade.title")}>
        <h2 className="simple-trade-question">
          {t("simpleTrade.question", { underlying: board.UnderlyingSymbol, expiry })}
        </h2>
        <div className="simple-trade-expectation">
          <fieldset aria-label={t("simpleTrade.view")}>
            {marketViews.map((offered) => (
              <Button
                key={offered}
                type="button"
                variant={view === offered ? "secondary" : "outline"}
                aria-pressed={view === offered}
                onClick={() => expect(offered)}
              >
                {t(`simpleTrade.views.${offered}`)}
              </Button>
            ))}
          </fieldset>
          <label htmlFor={budgetId}>{t("simpleTrade.budget")}</label>
          <Input
            id={budgetId}
            inputMode="decimal"
            value={typedBudget}
            aria-invalid={!(budget > 0)}
            onChange={(event) => setTypedBudget(event.target.value)}
          />
        </div>
        <HorizonChart
          market={market}
          history={history}
          scale={scale}
          targets={targetsOf(view, target, market.spot)}
          onTarget={aimAt}
          idea={drawn}
          expiry={expiry}
        />
        {!isReliable && <output className="panel-hint">{t("client.chain.unreliable")}</output>}
        {ideas.length === 0 && <p className="panel-hint">{t("simpleTrade.noIdea")}</p>}
        <ul className="simple-trade-ideas" aria-label={t("simpleTrade.ideas")}>
          {ideas.map((idea) => (
            <IdeaCard
              key={idea.name}
              idea={idea}
              isDrawn={idea === drawn}
              onDraw={() => setFollowed(idea.name)}
              onAsk={canRequestPrices ? () => ask(idea) : undefined}
              canAsk={isReliable && idea.contracts > 0}
            />
          ))}
        </ul>
        <p className="panel-hint">{t("simpleTrade.noAdvice")}</p>
      </section>
      {canRequestPrices && <ClientTicket board={board} howToStart={t("simpleTrade.howToStart")} />}
    </div>
  );
}

type IdeaCardProps = {
  idea: TradeIdea;
  isDrawn: boolean;
  onDraw: () => void;
  onAsk: (() => void) | undefined;
  canAsk: boolean;
};

function IdeaCard({ idea, isDrawn, onDraw, onAsk, canAsk }: Readonly<IdeaCardProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const strikes = idea.legs.map((leg) => formatters.strike.format(leg.strike));
  const name = t(`simpleTrade.names.${idea.name}`);
  const figures = [
    ["gain", formatters.priceChange.format(idea.gainAtTheTarget)],
    ["mostLoss", formatters.price.format(idea.cost)],
    ["breakeven", idea.breakevens.map((price) => formatters.strike.format(price)).join(" · ")],
    ["chance", formatters.percent.format(idea.chance)],
  ] as const;
  return (
    <li className="simple-trade-idea" data-drawn={isDrawn}>
      <h3>{name}</h3>
      <p>{t(`simpleTrade.explained.${idea.name}`, { first: strikes[0], second: strikes[1] })}</p>
      {idea.contracts > 0 ? (
        <>
          <p className="simple-trade-cost">
            {t("simpleTrade.pays", { amount: formatters.price.format(idea.cost) })}{" "}
            <span>
              {t("simpleTrade.contracts", {
                count: idea.contracts,
                contracts: formatters.amount.format(idea.contracts),
              })}
            </span>
          </p>
          <dl>
            {figures.map(([figure, value]) => (
              <div key={figure}>
                <dt>{t(`simpleTrade.figures.${figure}`)}</dt>
                <dd>{value}</dd>
              </div>
            ))}
          </dl>
        </>
      ) : (
        <p className="simple-trade-cost">
          {t("simpleTrade.budgetTooSmall", { amount: formatters.price.format(idea.smallestBudget) })}
        </p>
      )}
      <div className="simple-trade-actions">
        <Button
          type="button"
          size="sm"
          variant="outline"
          aria-pressed={isDrawn}
          aria-label={t("simpleTrade.drawNamed", { idea: name })}
          onClick={onDraw}
        >
          {t("simpleTrade.draw")}
        </Button>
        {onAsk && (
          <Button
            type="button"
            size="sm"
            disabled={!canAsk}
            aria-label={t("simpleTrade.askNamed", { idea: name })}
            onClick={onAsk}
          >
            {t("simpleTrade.ask")}
          </Button>
        )}
      </div>
    </li>
  );
}
