import {
  HttpTransportType,
  type HubConnection,
  HubConnectionBuilder,
  type IHttpConnectionOptions,
  LogLevel,
} from "@microsoft/signalr";
import { MessagePackHubProtocol } from "@microsoft/signalr-protocol-msgpack";
import { optionChainHubPath, quoteRequestHubPath } from "./hubPaths";

export const optionChainHubOptions: IHttpConnectionOptions = {
  skipNegotiation: true,
  transport: HttpTransportType.WebSockets,
};

export function hubUrlOf(path: string, scope: { location?: { href: string } } = globalThis): string {
  return scope.location === undefined ? path : new URL(path, scope.location.href).href;
}

export const reconnectionDelaysInMilliseconds = [0, 500, 1_000, 2_000, 5_000, 10_000];

export function buildOptionChainHub(): HubConnection {
  return new HubConnectionBuilder()
    .withUrl(hubUrlOf(optionChainHubPath), optionChainHubOptions)
    .withHubProtocol(new MessagePackHubProtocol())
    .withAutomaticReconnect(reconnectionDelaysInMilliseconds)
    .configureLogging(LogLevel.Warning)
    .build();
}

export function buildQuoteRequestHub(): HubConnection {
  return new HubConnectionBuilder()
    .withUrl(hubUrlOf(quoteRequestHubPath), optionChainHubOptions)
    .withHubProtocol(new MessagePackHubProtocol())
    .withAutomaticReconnect(reconnectionDelaysInMilliseconds)
    .configureLogging(LogLevel.Warning)
    .build();
}

export const hubBuilders: Readonly<Record<string, () => HubConnection>> = {
  [optionChainHubPath]: buildOptionChainHub,
  [quoteRequestHubPath]: buildQuoteRequestHub,
};
