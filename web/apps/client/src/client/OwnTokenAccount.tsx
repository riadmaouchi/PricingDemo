import { readFromGateway } from "@pricing/desk-kit/gateway/gatewayRequests";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useQuery } from "@tanstack/react-query";
import { useId } from "react";
import { useTranslation } from "react-i18next";
import { addOwnTokenAccountMessages } from "../i18n/ownTokenAccountMessages";
import "./OwnTokenAccount.css";

addOwnTokenAccountMessages();

export type OwnMovement = {
  movementId: string;
  kind: "Deposit" | "Issuance" | "Transfer" | "Redemption" | "Pledge" | "PledgeRelease";
  isReceived: boolean;
  amount: number;
  recordedAt: string;
};

export type OwnSettlement = {
  tradeId: string;
  isBought: boolean;
  underlyingSymbol: string;
  expiryDate: string;
  strike: number;
  right: string;
  quantity: number;
  premium: number;
  tradedAt: string;
  settledAt: string | null;
};

export type OwnTokenAccountReading = {
  balance: number;
  dollarsAwaitingIssuance: number;
  pledged: number;
  margin: {
    isMeasured: boolean;
    required: number | null;
    collateralValue: number;
    tokensMissing: number | null;
    callDueAt: string | null;
  };
  settlementsAreOpen: boolean;
  isFrozen: boolean;
  movements: OwnMovement[];
  settlements: OwnSettlement[];
};

export const ownTokenAccountPath = "/api/token-ledger/accounts/mine";
const refreshInMilliseconds = 15_000;

function kindShownOf(movement: OwnMovement) {
  if (movement.kind !== "Transfer") {
    return movement.kind;
  }
  return movement.isReceived ? "Received" : "Sent";
}

function settlementStateOf(settlement: OwnSettlement) {
  if (settlement.settledAt !== null) {
    return "settled";
  }
  return settlement.isBought ? "awaitingYourPayment" : "awaitingTheDesk";
}

function AccountWarnings({ account }: Readonly<{ account: OwnTokenAccountReading }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const { margin } = account;
  return (
    <>
      {account.isFrozen && (
        <p className="own-tokens-warning" role="alert">
          {t("ownTokens.frozen")}
        </p>
      )}
      {margin.callDueAt !== null && (
        <p className="own-tokens-warning" role="alert">
          {t("ownTokens.marginCall", {
            missing: formatters.units.format(margin.tokensMissing ?? 0),
            due: formatters.appointment.format(Date.parse(margin.callDueAt)),
          })}
        </p>
      )}
      {!margin.isMeasured && (
        <p className="own-tokens-warning" role="status">
          {t("ownTokens.marginUnknown")}
        </p>
      )}
      {!account.settlementsAreOpen && (
        <p className="own-tokens-warning" role="status">
          {t("ownTokens.settlementsClosed")}
        </p>
      )}
    </>
  );
}

function OwnSettlements({ settlements }: Readonly<{ settlements: readonly OwnSettlement[] }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  return (
    <details className="own-tokens-lines">
      <summary>{t("ownTokens.settlements")}</summary>
      <ul>
        {settlements.map((settlement) => {
          const state = settlementStateOf(settlement);
          return (
            <li key={settlement.tradeId}>
              <span>
                {[
                  t(settlement.isBought ? "trades.sides.Buy" : "trades.sides.Sell"),
                  formatters.units.format(settlement.quantity),
                  settlement.underlyingSymbol,
                  formatters.expiry.format(Date.parse(settlement.expiryDate)),
                  formatters.strike.format(settlement.strike),
                  t(settlement.right === "Put" ? "trades.rights.Put" : "trades.rights.Call"),
                ].join(" ")}
              </span>
              <span className="own-tokens-amount">{formatters.units.format(settlement.premium)}</span>
              <span data-state={state}>{t(`ownTokens.${state}`)}</span>
            </li>
          );
        })}
      </ul>
    </details>
  );
}

function OwnMovements({ movements }: Readonly<{ movements: readonly OwnMovement[] }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  return (
    <details className="own-tokens-lines">
      <summary>{t("ownTokens.movements")}</summary>
      <ul>
        {movements.map((movement) => (
          <li key={movement.movementId}>
            <span>{t(`ownTokens.kinds.${kindShownOf(movement)}`)}</span>
            <span className="own-tokens-amount">{formatters.units.format(movement.amount)}</span>
            <time dateTime={movement.recordedAt}>{formatters.appointment.format(Date.parse(movement.recordedAt))}</time>
          </li>
        ))}
      </ul>
    </details>
  );
}

export function OwnTokenAccount() {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const titleId = useId();
  const { data: account, isError } = useQuery({
    queryKey: ["own-token-account"],
    queryFn: () => readFromGateway<OwnTokenAccountReading>(ownTokenAccountPath),
    refetchInterval: refreshInMilliseconds,
  });
  if (!account) {
    return isError ? <p className="panel-hint">{t("ownTokens.unavailable")}</p> : null;
  }
  const required = account.margin.required;
  const figures = [
    ["balance", formatters.units.format(account.balance)],
    ["pledged", formatters.units.format(account.pledged)],
    ["marginRequired", required === null ? t("ownTokens.notMeasured") : formatters.units.format(required)],
    ["awaitingIssuance", formatters.units.format(account.dollarsAwaitingIssuance)],
  ] as const;
  return (
    <section className="own-tokens" aria-labelledby={titleId}>
      <h2 id={titleId} className="panel-title">
        {t("ownTokens.title")}
      </h2>
      <p className="panel-hint">{t("ownTokens.simulated")}</p>
      <AccountWarnings account={account} />
      <dl className="own-tokens-figures">
        {figures.map(([figure, value]) => (
          <div key={figure}>
            <dt>{t(`ownTokens.${figure}`)}</dt>
            <dd>{value}</dd>
          </div>
        ))}
      </dl>
      {account.settlements.length > 0 && <OwnSettlements settlements={account.settlements} />}
      {account.movements.length > 0 && <OwnMovements movements={account.movements} />}
    </section>
  );
}
