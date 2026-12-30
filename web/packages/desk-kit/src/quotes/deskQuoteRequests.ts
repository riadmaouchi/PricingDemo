import { useContext } from "react";
import type {
  AutoPricingRuleMessage,
  AutoPricingRulesMessage,
  DeskStressMessage,
  HedgeCostMessage,
  HedgeOrderMessage,
  HedgeOrderRequestMessage,
  HedgeOutcomeMessage,
  HedgeResultMessage,
  LegQuoteMessage,
  ParentOrderMessage,
  StressHedgesMessage,
  TradeRiskMessage,
  ValueAtRiskMessage,
} from "../wire/deskWire.generated";
import { blotterFollowing } from "./blotterChanges";
import { QuoteRequestClientContext } from "./clientQuoteRequests";
import { type QuoteRequestHub, type StopWatching, sharedQuoteRequestHub } from "./quoteRequestHub";
import type { DeskQuotingMessage, QuoteStreamMessage } from "./quoteStreams";

export interface DeskQuoteRequests {
  watchBlotter(onViews: (views: QuoteStreamMessage[]) => void): StopWatching;
  adjustAutomaticPricing(requestId: string, halfSpreadInTicks: number, skewInTicks: number): Promise<void>;
  priceManually(requestId: string, bid: string | null, ask: string | null): Promise<void>;
  priceByLeg(requestId: string, legs: LegQuoteMessage[]): Promise<void>;
  shiftVolatility(requestId: string, volatilityPoints: number): Promise<void>;
  pull(requestId: string): Promise<void>;
  resume(requestId: string): Promise<void>;
  reject(requestId: string, reason: string): Promise<void>;
  takeOn(requestId: string): Promise<void>;
  handOver(requestId: string, colleague: string): Promise<void>;
  release(requestId: string): Promise<void>;
  haltQuoting(reason: string): Promise<number>;
  resumeQuoting(): Promise<void>;
  describeDesk(): Promise<DeskQuotingMessage>;
  askLimitRaise(limit: string, raisedTo: string, reason: string): Promise<string | null>;
  approveLimitRaise(raiseId: string): Promise<string | null>;
  endLimitRaise(raiseId: string): Promise<string | null>;
  reportPresence(): Promise<void>;
  describeAutoPricingRules(): Promise<AutoPricingRulesMessage>;
  setAutoPricingRules(rules: AutoPricingRuleMessage[]): Promise<string | null>;
  setClientTier(clientId: string, tier: string | null): Promise<string | null>;
  hedge(underlyingSymbol: string, side: "Buy" | "Sell", units: string): Promise<HedgeOutcomeMessage>;
  estimateHedgeCost(
    underlyingSymbol: string,
    side: "Buy" | "Sell",
    units: string,
    durationInMinutes: number,
  ): Promise<HedgeCostMessage>;
  describeDeskParentOrders(): Promise<ParentOrderMessage[]>;
  pauseParentOrder(orderId: string): Promise<ParentOrderMessage>;
  resumeParentOrder(orderId: string): Promise<ParentOrderMessage>;
  stopParentOrder(orderId: string): Promise<ParentOrderMessage>;
  startHedgeOrder(request: HedgeOrderRequestMessage): Promise<HedgeOrderMessage>;
  pauseHedgeOrder(orderId: string): Promise<HedgeOrderMessage>;
  resumeHedgeOrder(orderId: string): Promise<HedgeOrderMessage>;
  cancelHedgeOrder(orderId: string): Promise<HedgeOrderMessage>;
  describeHedgeOrders(): Promise<HedgeOrderMessage[]>;
  describeDeskStress(): Promise<DeskStressMessage>;
  describeValueAtRisk(): Promise<ValueAtRiskMessage>;
  describeHedgeResult(sinceUnixMilliseconds: number): Promise<HedgeResultMessage>;
  proposeStressHedges(underlyingSymbol: string): Promise<StressHedgesMessage | null>;
  describeTradeRisk(requestId: string): Promise<TradeRiskMessage | null>;
}

export function deskQuoteRequestsOver(hub: QuoteRequestHub): DeskQuoteRequests {
  return {
    watchBlotter: (onViews) => hub.watch("WatchBlotter", [], blotterFollowing(onViews), () => {}),
    adjustAutomaticPricing: (requestId, halfSpreadInTicks, skewInTicks) =>
      hub.call("AdjustAutomaticPricing", requestId, halfSpreadInTicks, skewInTicks),
    priceManually: (requestId, bid, ask) => hub.call("PriceManually", requestId, bid, ask),
    priceByLeg: (requestId, legs) => hub.call("PriceByLeg", requestId, legs),
    shiftVolatility: (requestId, volatilityPoints) => hub.call("ShiftVolatility", requestId, volatilityPoints),
    pull: (requestId) => hub.call("Pull", requestId),
    resume: (requestId) => hub.call("Resume", requestId),
    reject: (requestId, reason) => hub.call("Reject", requestId, reason),
    takeOn: (requestId) => hub.call("TakeOn", requestId),
    handOver: (requestId, colleague) => hub.call("HandOver", requestId, colleague),
    release: (requestId) => hub.call("Release", requestId),
    haltQuoting: (reason) => hub.call("HaltQuoting", reason),
    resumeQuoting: () => hub.call("ResumeQuoting"),
    describeDesk: () => hub.call("DescribeDesk"),
    askLimitRaise: (limit, raisedTo, reason) => hub.call("AskLimitRaise", limit, raisedTo, reason),
    approveLimitRaise: (raiseId) => hub.call("ApproveLimitRaise", raiseId),
    endLimitRaise: (raiseId) => hub.call("EndLimitRaise", raiseId),
    reportPresence: () => hub.call("ReportPresence"),
    describeAutoPricingRules: () => hub.call("DescribeAutoPricingRules"),
    setAutoPricingRules: (rules) => hub.call("SetAutoPricingRules", rules),
    setClientTier: (clientId, tier) => hub.call("SetClientTier", clientId, tier),
    hedge: (underlyingSymbol, side, units) => hub.call("Hedge", underlyingSymbol, side, units),
    estimateHedgeCost: (underlyingSymbol, side, units, durationInMinutes) =>
      hub.call("EstimateHedgeCost", underlyingSymbol, side, units, durationInMinutes),
    describeDeskParentOrders: () => hub.call("DescribeDeskParentOrders"),
    pauseParentOrder: (orderId) => hub.call("PauseParentOrder", orderId),
    resumeParentOrder: (orderId) => hub.call("ResumeParentOrder", orderId),
    stopParentOrder: (orderId) => hub.call("StopParentOrder", orderId),
    startHedgeOrder: (request) => hub.call("StartHedgeOrder", request),
    pauseHedgeOrder: (orderId) => hub.call("PauseHedgeOrder", orderId),
    resumeHedgeOrder: (orderId) => hub.call("ResumeHedgeOrder", orderId),
    cancelHedgeOrder: (orderId) => hub.call("CancelHedgeOrder", orderId),
    describeHedgeOrders: () => hub.call("DescribeHedgeOrders"),
    describeDeskStress: () => hub.call("DescribeDeskStress"),
    describeValueAtRisk: () => hub.call("DescribeValueAtRisk"),
    describeHedgeResult: (sinceUnixMilliseconds) => hub.call("DescribeHedgeResult", sinceUnixMilliseconds),
    proposeStressHedges: (underlyingSymbol) => hub.call("ProposeStressHedges", underlyingSymbol),
    describeTradeRisk: (requestId) => hub.call("DescribeTradeRisk", requestId),
  };
}

let sharedDeskRequests: DeskQuoteRequests | null = null;

export function useDeskQuoteRequests(): DeskQuoteRequests {
  const provided = useContext(QuoteRequestClientContext);
  if (provided) {
    return provided;
  }
  sharedDeskRequests ??= deskQuoteRequestsOver(sharedQuoteRequestHub());
  return sharedDeskRequests;
}
