import { type HubConnection, HubConnectionBuilder, HubConnectionState, LogLevel } from "@microsoft/signalr";
import { MessagePackHubProtocol } from "@microsoft/signalr-protocol-msgpack";
import { optionChainHubOptions } from "../chains/optionChainHub";
import type { HubArguments, HubResult } from "../wire/deskWire";
import type * as Wire from "../wire/deskWire.generated";

const quoteRequestHubPath = "/hubs/quote-requests";

export type StopWatching = () => void;

type Invocations = Wire.QuoteRequestHubInvocations;
type Streams = Wire.QuoteRequestHubStreams;

export type QuoteRequestHub = {
  call<Method extends keyof Invocations, Result extends HubResult<Invocations, Method>>(
    method: Method,
    ...args: HubArguments<Invocations, Method>
  ): Promise<Result>;
  watch<Method extends keyof Streams, Item extends HubResult<Streams, Method>>(
    method: Method,
    args: HubArguments<Streams, Method>,
    onItem: (item: Item) => void,
    onEnd: () => void,
  ): StopWatching;
};

const reconnectionDelaysInMilliseconds = [0, 500, 1_000, 2_000, 5_000, 10_000];

const resubscriptionDelayInMilliseconds = 1_000;

export function signalRQuoteRequestHub(): QuoteRequestHub {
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

  return { call, watch };
}

let sharedHub: QuoteRequestHub | null = null;

export function sharedQuoteRequestHub(): QuoteRequestHub {
  sharedHub ??= signalRQuoteRequestHub();
  return sharedHub;
}
