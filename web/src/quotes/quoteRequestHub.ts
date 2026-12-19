import type { SharedHubConnection } from "../chains/sharedHubConnection";
import { deskHubConnection } from "../realtime/deskHubConnection";
import { quoteRequestHubPath } from "../realtime/hubPaths";
import type { HubArguments, HubResult } from "../wire/deskWire";
import type * as Wire from "../wire/deskWire.generated";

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

const resubscriptionDelayInMilliseconds = 1_000;

export const quoteRequestConnection: SharedHubConnection = deskHubConnection(quoteRequestHubPath, () =>
  import("../realtime/hubBuilders").then((builders) => builders.buildQuoteRequestHub()),
);

export function signalRQuoteRequestHub(hub: SharedHubConnection = quoteRequestConnection): QuoteRequestHub {
  const connected = () => hub.connected();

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
    const stopResubscribing = hub.onReconnected(subscribe);
    subscribe();
    return () => {
      stopped = true;
      clearTimeout(retry);
      stopResubscribing();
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
