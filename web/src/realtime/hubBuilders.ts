import {
  HttpTransportType,
  type HubConnection,
  HubConnectionBuilder,
  type IHttpConnectionOptions,
  LogLevel,
} from "@microsoft/signalr";
import { MessagePackHubProtocol } from "@microsoft/signalr-protocol-msgpack";

export const optionChainHubPath = "/hubs/option-chains";

export const optionChainHubOptions: IHttpConnectionOptions = {
  skipNegotiation: true,
  transport: HttpTransportType.WebSockets,
};

export const reconnectionDelaysInMilliseconds = [0, 500, 1_000, 2_000, 5_000, 10_000];

export function buildOptionChainHub(): HubConnection {
  return new HubConnectionBuilder()
    .withUrl(optionChainHubPath, optionChainHubOptions)
    .withHubProtocol(new MessagePackHubProtocol())
    .withAutomaticReconnect(reconnectionDelaysInMilliseconds)
    .configureLogging(LogLevel.Warning)
    .build();
}

export const quoteRequestHubPath = "/hubs/quote-requests";

export function buildQuoteRequestHub(): HubConnection {
  return new HubConnectionBuilder()
    .withUrl(quoteRequestHubPath, optionChainHubOptions)
    .withHubProtocol(new MessagePackHubProtocol())
    .withAutomaticReconnect(reconnectionDelaysInMilliseconds)
    .configureLogging(LogLevel.Warning)
    .build();
}

export const hubBuilders: Readonly<Record<string, () => HubConnection>> = {
  [optionChainHubPath]: buildOptionChainHub,
  [quoteRequestHubPath]: buildQuoteRequestHub,
};
