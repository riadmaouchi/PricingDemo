import { quoteRequestOf } from "@pricing/desk-kit/chains/quoteRequests";
import { buildStrikeRows } from "@pricing/desk-kit/chains/strikeRows";
import { type ChainSelection, useOptionChainStream } from "@pricing/desk-kit/chains/useOptionChainStream";
import { readFromGateway } from "@pricing/desk-kit/gateway/gatewayRequests";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { chainNameOf } from "@pricing/desk-kit/i18n/optionNames";
import { useQuoteTickets } from "@pricing/desk-kit/quotes/quoteTickets";
import { useDeskClock } from "@pricing/desk-kit/shell/deskClock";
import { useQuery } from "@tanstack/react-query";
import { useId, useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import {
  listedExpiryOf,
  nearestListedStrikesOf,
  type PriceRequestWords,
  type ReadRequest,
  readPriceRequest,
} from "./priceRequestWords";
import "./PriceRequestBar.css";

type PriceRequestBarProps = {
  onShowChain: (chain: ChainSelection) => void;
  readExpiries?: (underlyingSymbol: string) => Promise<string[]>;
};

const listedExpiriesOf = (underlyingSymbol: string) =>
  readFromGateway<string[]>(`/api/instruments/underlyings/${encodeURIComponent(underlyingSymbol)}/expiries`);

export function PriceRequestBar({ onShowChain, readExpiries = listedExpiriesOf }: Readonly<PriceRequestBarProps>) {
  const { t } = useTranslation();
  const clock = useDeskClock();
  const inputId = useId();
  const [text, setText] = useState("");
  const [read, setRead] = useState<ReadRequest | null>(null);
  const complete = read !== null && read.missing.length === 0 ? read.request : null;
  const underlying = complete?.underlying ?? null;
  const expiries = useQuery({
    queryKey: ["expiries", underlying],
    queryFn: () => readExpiries(underlying ?? ""),
    enabled: underlying !== null,
    staleTime: 60_000,
  });
  const expiryDate =
    complete?.expiry && expiries.data
      ? listedExpiryOf(complete.underlying ?? "", complete.expiry, expiries.data, clock.now())
      : null;

  return (
    <form
      className="price-request-bar"
      onSubmit={(event) => {
        event.preventDefault();
        setRead(readPriceRequest(text));
      }}
    >
      <label htmlFor={inputId} className="price-request-bar-label">
        {t("client.inWords.label")}
      </label>
      <div className="price-request-bar-row">
        <Input
          id={inputId}
          value={text}
          placeholder={t("client.inWords.placeholder")}
          autoComplete="off"
          spellCheck={false}
          onChange={(event) => setText(event.target.value)}
        />
        <Button type="submit" size="sm" variant="secondary" disabled={text.trim() === ""}>
          {t("client.inWords.read")}
        </Button>
      </div>
      <div className="price-request-bar-outcome" aria-live="polite">
        {read && <ReadingNotes read={read} />}
        {complete && expiries.data && expiries.data.length === 0 && (
          <p>{t("client.inWords.noUnderlying", { underlying })}</p>
        )}
        {complete && expiries.data && expiries.data.length > 0 && expiryDate === null && (
          <p>{t("client.inWords.noExpiry", { underlying })}</p>
        )}
        {complete && expiries.isError && <p>{t("client.inWords.noUnderlying", { underlying })}</p>}
        {complete && underlying && expiryDate && (
          <ListedOption
            key={`${underlying}-${expiryDate}-${complete.strike}-${complete.right}`}
            request={complete}
            selection={{ underlyingSymbol: underlying, expiryDate }}
            onShowChain={onShowChain}
          />
        )}
      </div>
    </form>
  );
}

function ReadingNotes({ read }: Readonly<{ read: ReadRequest }>) {
  const { t } = useTranslation();
  return (
    <>
      {read.missing.length > 0 && (
        <p>
          {t("client.inWords.missing", {
            fields: read.missing.map((field) => t(`client.inWords.fields.${field}`)).join(", "),
          })}
        </p>
      )}
      {read.unread.length > 0 && <p>{t("client.inWords.unread", { words: read.unread.join(" ") })}</p>}
      {read.asksForAStrategy && <p>{t("client.inWords.strategy")}</p>}
    </>
  );
}

type ListedOptionProps = {
  request: PriceRequestWords;
  selection: ChainSelection;
  onShowChain: (chain: ChainSelection) => void;
};

function ListedOption({ request, selection, onShowChain }: Readonly<ListedOptionProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const { open } = useQuoteTickets();
  const chain = useMemo(
    () => ({ underlyingSymbol: selection.underlyingSymbol, expiryDate: selection.expiryDate }),
    [selection.underlyingSymbol, selection.expiryDate],
  );
  const { board } = useOptionChainStream(chain);
  const strike = request.strike ?? Number.NaN;
  const right = request.right ?? "Call";
  if (!board || board.UnderlyingSymbol !== chain.underlyingSymbol || board.ExpiryDate !== chain.expiryDate) {
    return <p>{t("client.inWords.waiting")}</p>;
  }
  const rows = buildStrikeRows(board);
  const option = quoteRequestOf(board, rows, strike, right === "Call" ? "call" : "put");
  if (option === null) {
    const nearest = nearestListedStrikesOf(
      strike,
      rows.map((row) => row.strike),
    ).map((listed) => formatters.strike.format(listed));
    return (
      <p>{t("client.inWords.noStrike", { strike: formatters.strike.format(strike), nearest: nearest.join(", ") })}</p>
    );
  }
  const contracts = request.contracts ?? 1;
  const sidePhrase = t(sidePhraseKeyOf(request.side), { contracts: formatters.amount.format(contracts) });
  const optionName = `${chainNameOf(chain.underlyingSymbol, chain.expiryDate, formatters)} ${formatters.strike.format(strike)} ${right}`;
  return (
    <div className="price-request-bar-understood">
      <p>{t("client.inWords.understood", { request: `${sidePhrase} · ${optionName}` })}</p>
      <Button
        type="button"
        size="sm"
        onClick={() => {
          open({ ...option, asked: { side: request.side, contracts } });
          onShowChain(chain);
        }}
      >
        {t("client.inWords.openTicket")}
      </Button>
    </div>
  );
}

function sidePhraseKeyOf(side: PriceRequestWords["side"]): string {
  if (side === "Buy") {
    return "client.inWords.buy";
  }
  return side === "Sell" ? "client.inWords.sell" : "client.inWords.either";
}
