import { GatewayRequestError, readFromGateway, replaceOnGateway } from "@pricing/desk-kit/gateway/gatewayRequests";
import { queryOptions } from "@tanstack/react-query";

export type ReserveAudit = {
  isBalanced: boolean;
  reserveDollars: number;
  tokensInCirculation: number;
  tokensHeldByAccounts: number;
  dollarsAwaitingIssuance: number;
  tokensGap: number;
  reserveGap: number;
};

export type SettlementOpening = {
  referenceToken: string;
  peg: "Unknown" | "Held" | "Strained" | "Lost";
  isOpen: boolean;
};

export type WaitingTrade = {
  tradeId: string;
  buyer: string;
  seller: string;
  underlyingSymbol: string;
  expiryDate: string;
  strike: number;
  right: string;
  quantity: number;
  premium: number;
  tradedAt: string;
};

export type MarginCall = { accountId: string; tokensMissing: number; dueAt: string; isOverdue: boolean };

export type IssuanceRequest = {
  movementId: string;
  account: string;
  amount: number;
  requestedBy: string;
  requestedAt: string;
  youMayApprove: boolean;
};

export type AccountFreeze = {
  accountId: string;
  reason: string;
  frozenBy: string;
  frozenAt: string;
  youMayLift: boolean;
};

export type DeskLedger = {
  reserve: ReserveAudit;
  opening: SettlementOpening;
  waitingTrades: WaitingTrade[];
  marginCalls: MarginCall[];
  issuanceRequests: IssuanceRequest[];
  freezes: AccountFreeze[];
};

export type TokenAccount = {
  accountId: string;
  balance: number;
  dollarsAwaitingIssuance: number;
  pledged: number;
  freeze: AccountFreeze | null;
};

export type AccountMargin = {
  isMeasured: boolean;
  required: number | null;
  haircut: number;
  tokensMissing: number | null;
};

export type AccountReading = { account: TokenAccount; margin: AccountMargin };

export const movementKinds = ["deposits", "issuances", "redemptions", "pledges", "pledge-releases"] as const;
export type MovementKind = (typeof movementKinds)[number];
export type MovementOrder = { movementId: string; kind: MovementKind; account: string; amount: number };

export const deskAccount = "desk";

export type DeskDebt = { trades: number; tokens: number };

export function deskDebtOf(waitingTrades: readonly WaitingTrade[]): DeskDebt {
  const unpaid = waitingTrades.filter((trade) => trade.buyer === deskAccount);
  return { trades: unpaid.length, tokens: unpaid.reduce((total, trade) => total + trade.premium, 0) };
}

const ledgerPath = "/api/token-ledger";
const refreshInMilliseconds = 10_000;
const mostLines = 200;

export const tokenLedgerKey = ["token-ledger"] as const;

async function readDeskLedger(): Promise<DeskLedger> {
  const [reserve, opening, waitingTrades, marginCalls, issuanceRequests, freezes] = await Promise.all([
    readFromGateway<ReserveAudit>(`${ledgerPath}/reserve`),
    readFromGateway<SettlementOpening>(`${ledgerPath}/settlement-opening`),
    readFromGateway<WaitingTrade[]>(`${ledgerPath}/settlements?awaitingOnly=true&count=${mostLines}`),
    readFromGateway<MarginCall[]>(`${ledgerPath}/margin-calls?openOnly=true&count=${mostLines}`),
    readFromGateway<IssuanceRequest[]>(`${ledgerPath}/issuance-requests`),
    readFromGateway<AccountFreeze[]>(`${ledgerPath}/account-freezes`),
  ]);
  return { reserve, opening, waitingTrades, marginCalls, issuanceRequests, freezes };
}

export const deskLedgerQuery = queryOptions({
  queryKey: [...tokenLedgerKey, "desk"],
  queryFn: readDeskLedger,
  refetchInterval: refreshInMilliseconds,
});

function unlessUnknown(error: unknown): null {
  if (error instanceof GatewayRequestError && error.status === 404) {
    return null;
  }
  throw error;
}

async function readAccount(accountId: string): Promise<AccountReading | null> {
  const path = `${ledgerPath}/accounts/${encodeURIComponent(accountId)}`;
  const account = await readFromGateway<TokenAccount>(path).catch(unlessUnknown);
  return account && { account, margin: await readFromGateway<AccountMargin>(`${path}/margin`) };
}

export function accountQueryOf(accountId: string) {
  return queryOptions({
    queryKey: [...tokenLedgerKey, "account", accountId],
    queryFn: () => readAccount(accountId),
    enabled: accountId !== "",
    refetchInterval: refreshInMilliseconds,
  });
}

export function recordMovement({ movementId, kind, account, amount }: MovementOrder): Promise<void> {
  return replaceOnGateway(`${ledgerPath}/${kind}/${movementId}`, { account, amount });
}

export function approveIssuance({ movementId, account, amount }: IssuanceRequest): Promise<void> {
  return recordMovement({ movementId, kind: "issuances", account, amount });
}

export type FreezeDecision = { decision: "account-freezes" | "account-freeze-lifts"; account: string; reason: string };

export function decideFreeze({ decision, account, reason }: FreezeDecision): Promise<void> {
  return replaceOnGateway(`${ledgerPath}/${decision}/${encodeURIComponent(account)}`, { reason });
}

const movementRefusals = [
  "NotEnoughTokens",
  "NotEnoughDollarsDeposited",
  "NotEnoughTokensPledged",
  "MarginNotMeasured",
  "PledgeNeededForTheMargin",
  "ReserveOutOfBalance",
  "MovementIdAlreadyUsed",
  "AccountFrozen",
  "AlreadyFrozen",
  "NotFrozen",
  "SameTrader",
] as const;

export type MovementRefusal = (typeof movementRefusals)[number] | "Refused" | "Unanswered";

export function wasAnswered(error: unknown): error is GatewayRequestError {
  return error instanceof GatewayRequestError && error.status < 500;
}

export function movementRefusalOf(error: unknown): MovementRefusal {
  if (!wasAnswered(error)) {
    return "Unanswered";
  }
  return movementRefusals.find((refusal) => refusal === error.refusal) ?? "Refused";
}
