import { type HubConnection, HubConnectionBuilder, HubConnectionState, LogLevel } from "@microsoft/signalr";
import { MessagePackHubProtocol } from "@microsoft/signalr-protocol-msgpack";
import { createContext, useContext } from "react";
import { optionChainHubOptions } from "../chains/optionChainHub";
import type { HubArguments, HubResult } from "../wire/deskWire";
import type * as Wire from "../wire/deskWire.generated";
import type {
  ClientSide,
  DeskQuotingMessage,
  QuoteAcceptanceMessage,
  QuotedOptionRequest,
  QuoteStreamMessage,
} from "./quoteStreams";
import type { StrategyLegRequest } from "./strategies";

const quoteRequestHubPath = "/hubs/quote-requests";

type StopWatching = () => void;

type Invocations = Wire.QuoteRequestHubInvocations;
type Streams = Wire.QuoteRequestHubStreams;

export interface QuoteRequestClient {
  requestStream(option: QuotedOptionRequest, quantity: string): Promise<QuoteStreamMessage>;
  requestStrategy(
    strategyName: string,
    option: QuotedOptionRequest,
    legs: StrategyLegRequest[],
    quantity: string,
  ): Promise<QuoteStreamMessage>;
  watchStream(requestId: string, onView: (view: QuoteStreamMessage) => void, onEnd: () => void): StopWatching;
  accept(
    requestId: string,
    quoteVersion: number,
    side: ClientSide,
    seenPrice: string | null,
  ): Promise<QuoteAcceptanceMessage>;
  cancel(requestId: string): Promise<void>;
  watchBlotter(onViews: (views: QuoteStreamMessage[]) => void): StopWatching;
  adjustAutomaticPricing(requestId: string, halfSpreadInTicks: number, skewInTicks: number): Promise<void>;
  priceManually(requestId: string, bid: string | null, ask: string | null): Promise<void>;
  shiftVolatility(requestId: string, volatilityPoints: number): Promise<void>;
  pull(requestId: string): Promise<void>;
  resume(requestId: string): Promise<void>;
  reject(requestId: string, reason: string): Promise<void>;
  haltQuoting(reason: string): Promise<number>;
  resumeQuoting(): Promise<void>;
  describeDesk(): Promise<DeskQuotingMessage>;
}

const reconnectionDelaysInMilliseconds = [0, 500, 1_000, 2_000, 5_000, 10_000];

const resubscriptionDelayInMilliseconds = 1_000;

export function signalRQuoteRequestClient(): QuoteRequestClient {
  let connection: HubConnection | null = null;
  let started: Promise<HubConnection> | null = null;
  const resubscriptionsAfterReconnect = new Set<() => void>();

  const connected = (): Promise<HubConnection> => {
    if (connection === null) {
      connection = new HubConnectionBuilder()
        .withUrl(quoteRequestHubPath, optionChainHubOptions)
        .withHubProtocol(new MessagePackHubProtocol())
        .withAutomaticReconnect(reconnectionDelaysInMilliseconds)
        .configureLogging(LogLevel.Warning)
        .build();
      connection.onreconnected(() => {
        for (const resubscribe of resubscriptionsAfterReconnect) {
          resubscribe();
        }
      });
    }
    if (started === null || connection.state === HubConnectionState.Disconnected) {
      const opening = connection;
      started = opening.start().then(() => opening);
      started.catch(() => {
        started = null;
      });
    }
    return started;
  };

  const watch = <Method extends keyof Streams, Item extends HubResult<Streams, Method>>(
    method: Method,
    args: HubArguments<Streams, Method>,
    onItem: (item: Item) => void,
    onEnd: () => void,
  ): StopWatching => {
    let stopped = false;
    let dispose = () => {};
    let retry: ReturnType<typeof setTimeout> | undefined;
    const subscribe = () => {
      dispose();
      connected()
        .then((hub) => {
          if (stopped) {
            return;
          }
          const subscription = hub.stream<Item>(method, ...args).subscribe({
            next: onItem,
            error: () => {
              onEnd();
              if (!stopped) {
                retry = setTimeout(subscribe, resubscriptionDelayInMilliseconds);
              }
            },
            complete: onEnd,
          });
          dispose = () => subscription.dispose();
        })
        .catch(() => {
          onEnd();
          if (!stopped) {
            retry = setTimeout(subscribe, resubscriptionDelayInMilliseconds);
          }
        });
    };
    resubscriptionsAfterReconnect.add(subscribe);
    subscribe();
    return () => {
      stopped = true;
      clearTimeout(retry);
      resubscriptionsAfterReconnect.delete(subscribe);
      dispose();
    };
  };

  const call = async <Method extends keyof Invocations, Result extends HubResult<Invocations, Method>>(
    method: Method,
    ...args: HubArguments<Invocations, Method>
  ): Promise<Result> => (await connected()).invoke<Result>(method, ...args);

  return {
    requestStream: (option, quantity) =>
      call(
        "RequestStream",
        option.optionId,
        option.underlyingSymbol,
        option.expiryDate,
        String(option.strike),
        option.right,
        quantity,
      ),
    requestStrategy: (strategyName, option, legs, quantity) =>
      call(
        "RequestStrategy",
        strategyName,
        option.underlyingSymbol,
        option.expiryDate,
        legs.map((leg) => ({
          OptionId: leg.optionId,
          Strike: String(leg.strike),
          Right: leg.right,
          Ratio: leg.ratio,
          Direction: leg.direction,
          ExpiryDate: leg.expiryDate ?? null,
        })),
        quantity,
      ),
    watchStream: (requestId, onView, onEnd) => watch("WatchStream", [requestId], onView, onEnd),
    accept: (requestId, quoteVersion, side, seenPrice) => call("Accept", requestId, quoteVersion, side, seenPrice),
    cancel: (requestId) => call("Cancel", requestId),
    watchBlotter: (onViews) => watch("WatchBlotter", [], onViews, () => {}),
    adjustAutomaticPricing: (requestId, halfSpreadInTicks, skewInTicks) =>
      call("AdjustAutomaticPricing", requestId, halfSpreadInTicks, skewInTicks),
    priceManually: (requestId, bid, ask) => call("PriceManually", requestId, bid, ask),
    shiftVolatility: (requestId, volatilityPoints) => call("ShiftVolatility", requestId, volatilityPoints),
    pull: (requestId) => call("Pull", requestId),
    resume: (requestId) => call("Resume", requestId),
    reject: (requestId, reason) => call("Reject", requestId, reason),
    haltQuoting: (reason) => call("HaltQuoting", reason),
    resumeQuoting: () => call("ResumeQuoting"),
    describeDesk: () => call("DescribeDesk"),
  };
}

export const QuoteRequestClientContext = createContext<QuoteRequestClient | null>(null);

let sharedClient: QuoteRequestClient | null = null;

export function useQuoteRequestClient(): QuoteRequestClient {
  const provided = useContext(QuoteRequestClientContext);
  if (provided) {
    return provided;
  }
  sharedClient ??= signalRQuoteRequestClient();
  return sharedClient;
}
