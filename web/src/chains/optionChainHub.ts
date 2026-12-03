import {
  HttpTransportType,
  type HubConnection,
  HubConnectionBuilder,
  type IHttpConnectionOptions,
  type IStreamResult,
  LogLevel,
} from "@microsoft/signalr";
import { MessagePackHubProtocol } from "@microsoft/signalr-protocol-msgpack";
import type { HubArguments, HubResult } from "../wire/deskWire";
import type * as Wire from "../wire/deskWire.generated";
import { type SharedHubConnection, sharedHubConnection } from "./sharedHubConnection";

const optionChainHubPath = "/hubs/option-chains";

export const optionChainHubOptions: IHttpConnectionOptions = {
  skipNegotiation: true,
  transport: HttpTransportType.WebSockets,
};

const reconnectionDelaysInMilliseconds = [0, 500, 1_000, 2_000, 5_000, 10_000];

export const optionChainConnection: SharedHubConnection = sharedHubConnection(() =>
  new HubConnectionBuilder()
    .withUrl(optionChainHubPath, optionChainHubOptions)
    .withHubProtocol(new MessagePackHubProtocol())
    .withAutomaticReconnect(reconnectionDelaysInMilliseconds)
    .configureLogging(LogLevel.Warning)
    .build(),
);

type Invocations = Wire.OptionChainHubInvocations;
type Streams = Wire.OptionChainHubStreams;

export function invokeOnOptionChainHub<Method extends keyof Invocations>(
  connection: HubConnection,
  method: Method,
  ...args: HubArguments<Invocations, Method>
): Promise<HubResult<Invocations, Method>> {
  return connection.invoke(method, ...args);
}

export function streamFromOptionChainHub<Method extends keyof Streams>(
  connection: HubConnection,
  method: Method,
  ...args: HubArguments<Streams, Method>
): IStreamResult<HubResult<Streams, Method>> {
  return connection.stream(method, ...args);
}
