import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { relativeTimeOf } from "@pricing/desk-kit/i18n/relativeTime";
import { useNow } from "@pricing/desk-kit/shell/useNow";
import { useQuery } from "@tanstack/react-query";
import { CircleCheckIcon, CloudOffIcon } from "lucide-react";
import { useId, useState } from "react";
import { useTranslation } from "react-i18next";
import { EmptyState } from "@/components/kit/EmptyState";
import { LoadingState } from "@/components/kit/LoadingState";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { FrozenAccounts } from "./FrozenAccounts";
import { IssuanceRequests } from "./IssuanceRequests";
import { LedgerAccountButton } from "./LedgerAccountButton";
import { LedgerFigures } from "./LedgerFigures";
import { TokenAccountPanel } from "./TokenAccountPanel";
import {
  deskAccount,
  deskDebtOf,
  deskLedgerQuery,
  type MarginCall,
  type ReserveAudit,
  type SettlementOpening,
  type WaitingTrade,
} from "./tokenLedger";
import "./TokenLedgerView.css";

addCockpitViewMessages();

const clockRefreshInMilliseconds = 30_000;

function Reserve({ reserve }: Readonly<{ reserve: ReserveAudit }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const titleId = useId();
  const amount = (value: number) => formatters.units.format(value);
  return (
    <section className="token-ledger-section" aria-labelledby={titleId}>
      <h3 id={titleId}>{t("tokens.reserve.title")}</h3>
      <p
        className={reserve.isBalanced ? "token-ledger-sound" : "token-ledger-alarm"}
        role={reserve.isBalanced ? "status" : "alert"}
      >
        {t(reserve.isBalanced ? "tokens.reserve.balanced" : "tokens.reserve.outOfBalance")}
      </p>
      <LedgerFigures
        figures={[
          { label: t("tokens.reserve.dollars"), value: amount(reserve.reserveDollars) },
          { label: t("tokens.reserve.circulation"), value: amount(reserve.tokensInCirculation) },
          { label: t("tokens.reserve.awaitingIssuance"), value: amount(reserve.dollarsAwaitingIssuance) },
          {
            label: t("tokens.reserve.reserveGap"),
            value: amount(reserve.reserveGap),
            isWrong: reserve.reserveGap !== 0,
          },
          { label: t("tokens.reserve.tokensGap"), value: amount(reserve.tokensGap), isWrong: reserve.tokensGap !== 0 },
        ]}
      />
    </section>
  );
}

type SettlementsProps = {
  opening: SettlementOpening;
  waitingTrades: readonly WaitingTrade[];
  now: number;
  onOpenAccount: (accountId: string) => void;
};

function Settlements({ opening, waitingTrades, now, onOpenAccount }: Readonly<SettlementsProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const titleId = useId();
  const deskDebt = deskDebtOf(waitingTrades);
  return (
    <section className="token-ledger-section" aria-labelledby={titleId}>
      <h3 id={titleId}>{t("tokens.settlements.title")}</h3>
      <p
        className={opening.isOpen ? "token-ledger-sound" : "token-ledger-alarm"}
        role={opening.isOpen ? "status" : "alert"}
      >
        {t(`tokens.settlements.peg.${opening.peg}`, { token: opening.referenceToken })}
      </p>
      {opening.isOpen && deskDebt.trades > 0 && (
        <p className="token-ledger-alarm" role="alert">
          {t("tokens.settlements.deskOwes", {
            count: deskDebt.trades,
            tokens: formatters.units.format(deskDebt.tokens),
          })}
        </p>
      )}
      {waitingTrades.length === 0 ? (
        <EmptyState
          icon={<CircleCheckIcon size={18} />}
          title={t("tokens.settlements.none")}
          hint={t("tokens.settlements.noneHint")}
        />
      ) : (
        <Table className="desk-table text-xs" aria-labelledby={titleId}>
          <TableHeader>
            <TableRow>
              {(["option", "quantity", "buyer", "premium", "waitingSince"] as const).map((column) => (
                <TableHead key={column}>{t(`tokens.settlements.${column}`)}</TableHead>
              ))}
            </TableRow>
          </TableHeader>
          <TableBody>
            {waitingTrades.map((trade) => (
              <TableRow key={trade.tradeId}>
                <TableCell>
                  {[
                    trade.underlyingSymbol,
                    formatters.expiry.format(Date.parse(trade.expiryDate)),
                    formatters.strike.format(trade.strike),
                    trade.right,
                  ].join(" ")}
                </TableCell>
                <TableCell>{formatters.units.format(trade.quantity)}</TableCell>
                <TableCell>
                  <LedgerAccountButton accountId={trade.buyer} onOpen={onOpenAccount} />
                </TableCell>
                <TableCell>{formatters.units.format(trade.premium)}</TableCell>
                <TableCell>
                  <time dateTime={trade.tradedAt} title={formatters.appointment.format(Date.parse(trade.tradedAt))}>
                    {relativeTimeOf(Date.parse(trade.tradedAt), now, formatters.relativeTime)}
                  </time>
                </TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
      )}
    </section>
  );
}

type MarginCallsProps = {
  calls: readonly MarginCall[];
  now: number;
  onOpenAccount: (accountId: string) => void;
};

function MarginCalls({ calls, now, onOpenAccount }: Readonly<MarginCallsProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const titleId = useId();
  return (
    <section className="token-ledger-section" aria-labelledby={titleId}>
      <h3 id={titleId}>{t("tokens.marginCalls.title")}</h3>
      {calls.length === 0 ? (
        <EmptyState
          icon={<CircleCheckIcon size={18} />}
          title={t("tokens.marginCalls.none")}
          hint={t("tokens.marginCalls.noneHint")}
        />
      ) : (
        <Table className="desk-table text-xs" aria-labelledby={titleId}>
          <TableHeader>
            <TableRow>
              {(["account", "tokensMissing", "due"] as const).map((column) => (
                <TableHead key={column}>{t(`tokens.marginCalls.${column}`)}</TableHead>
              ))}
            </TableRow>
          </TableHeader>
          <TableBody>
            {calls.map((call) => (
              <TableRow key={call.accountId}>
                <TableCell>
                  <LedgerAccountButton accountId={call.accountId} onOpen={onOpenAccount} />
                </TableCell>
                <TableCell>{formatters.units.format(call.tokensMissing)}</TableCell>
                <TableCell className={call.isOverdue ? "token-ledger-overdue" : undefined}>
                  <time dateTime={call.dueAt} title={formatters.appointment.format(Date.parse(call.dueAt))}>
                    {t(call.isOverdue ? "tokens.marginCalls.overdue" : "tokens.marginCalls.dueIn", {
                      time: relativeTimeOf(Date.parse(call.dueAt), now, formatters.relativeTime),
                    })}
                  </time>
                </TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
      )}
    </section>
  );
}

export function TokenLedgerView() {
  const { t } = useTranslation();
  const now = useNow(clockRefreshInMilliseconds);
  const [accountId, setAccountId] = useState(deskAccount);
  const ledger = useQuery(deskLedgerQuery);
  return (
    <section className="token-ledger" aria-label={t("tokens.title")}>
      <h2 className="panel-title">{t("tokens.title")}</h2>
      <p className="panel-hint">{t("tokens.simulated")}</p>
      {ledger.isPending && <LoadingState label={t("tokens.loading")} />}
      {ledger.isError && (
        <EmptyState
          tone="error"
          icon={<CloudOffIcon size={18} />}
          title={t("tokens.unavailable")}
          hint={t(ledger.data ? "tokens.lastReadShown" : "tokens.unavailableHint")}
        />
      )}
      {ledger.data && (
        <>
          <Reserve reserve={ledger.data.reserve} />
          {ledger.data.issuanceRequests.length > 0 && (
            <IssuanceRequests requests={ledger.data.issuanceRequests} now={now} onOpenAccount={setAccountId} />
          )}
          {ledger.data.freezes.length > 0 && (
            <FrozenAccounts freezes={ledger.data.freezes} now={now} onOpenAccount={setAccountId} />
          )}
          <MarginCalls calls={ledger.data.marginCalls} now={now} onOpenAccount={setAccountId} />
          <Settlements
            opening={ledger.data.opening}
            waitingTrades={ledger.data.waitingTrades}
            now={now}
            onOpenAccount={setAccountId}
          />
        </>
      )}
      <TokenAccountPanel key={accountId} accountId={accountId} onOpen={setAccountId} />
    </section>
  );
}
