import type { IStreamResult } from "@microsoft/signalr";
import { deskHubConnection } from "../realtime/deskHubConnection";
import { buildOptionChainHub, optionChainHubOptions, optionChainHubPath } from "../realtime/hubBuilders";
import type { HubArguments, HubResult } from "../wire/deskWire";
import type * as Wire from "../wire/deskWire.generated";
import type { DeskHubConnection, SharedHubConnection } from "./sharedHubConnection";

export { optionChainHubOptions };

export const optionChainConnection: SharedHubConnection = deskHubConnection(optionChainHubPath, buildOptionChainHub);

type Invocations = Wire.OptionChainHubInvocations;
type Streams = Wire.OptionChainHubStreams;

export function invokeOnOptionChainHub<Method extends keyof Invocations>(
  connection: DeskHubConnection,
  method: Method,
  ...args: HubArguments<Invocations, Method>
): Promise<HubResult<Invocations, Method>> {
  return connection.invoke(method, ...args);
}

export function streamFromOptionChainHub<Method extends keyof Streams>(
  connection: DeskHubConnection,
  method: Method,
  ...args: HubArguments<Streams, Method>
): IStreamResult<HubResult<Streams, Method>> {
  return connection.stream(method, ...args);
}
