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

export type DeskLedger = {
  reserve: ReserveAudit;
  opening: SettlementOpening;
  waitingTrades: WaitingTrade[];
  marginCalls: MarginCall[];
};

export type TokenAccount = {
  accountId: string;
  balance: number;
  dollarsAwaitingIssuance: number;
  pledged: number;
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

const ledgerPath = "/api/token-ledger";
const refreshInMilliseconds = 10_000;
const mostLines = 200;

export const tokenLedgerKey = ["token-ledger"] as const;

async function readDeskLedger(): Promise<DeskLedger> {
  const [reserve, opening, waitingTrades, marginCalls] = await Promise.all([
    readFromGateway<ReserveAudit>(`${ledgerPath}/reserve`),
    readFromGateway<SettlementOpening>(`${ledgerPath}/settlement-opening`),
    readFromGateway<WaitingTrade[]>(`${ledgerPath}/settlements?awaitingOnly=true&count=${mostLines}`),
    readFromGateway<MarginCall[]>(`${ledgerPath}/margin-calls?openOnly=true&count=${mostLines}`),
  ]);
  return { reserve, opening, waitingTrades, marginCalls };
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

const movementRefusals = [
  "NotEnoughTokens",
  "NotEnoughDollarsDeposited",
  "NotEnoughTokensPledged",
  "MarginNotMeasured",
  "PledgeNeededForTheMargin",
  "ReserveOutOfBalance",
  "MovementIdAlreadyUsed",
] as const;

export type MovementRefusal = (typeof movementRefusals)[number] | "Refused";

export function wasAnswered(error: unknown): error is GatewayRequestError {
  return error instanceof GatewayRequestError && error.status < 500;
}

export function movementRefusalOf(error: GatewayRequestError): MovementRefusal {
  return movementRefusals.find((refusal) => refusal === error.refusal) ?? "Refused";
}
