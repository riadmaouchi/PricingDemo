import { createRequire } from "node:module";
import { setTimeout as waitFor } from "node:timers/promises";
import { gapsOf, startedWithin, streamVerdict } from "./platformResilience.ts";

const require = createRequire(new URL("../web/package.json", import.meta.url));
const { HubConnectionBuilder, HttpTransportType, LogLevel } = require("@microsoft/signalr");
const { MessagePackHubProtocol } = require("@microsoft/signalr-protocol-msgpack");

interface BoardMessage {
  Kind: string;
  Sequence?: number;
  SpotPrice?: number;
  IsSpotStale?: boolean;
  PricingParametersVersion?: number;
}

const [deskUrl, cookie, underlyingSymbol, expiryDate, durationSeconds = "15", maximumGapSeconds = ""] = process.argv.slice(2);
const connection = new HubConnectionBuilder()
  .withUrl(`${deskUrl}/hubs/option-chains`, { headers: { Cookie: cookie }, transport: HttpTransportType.WebSockets, skipNegotiation: true })
  .withHubProtocol(new MessagePackHubProtocol())
  .withAutomaticReconnect([0, 500, 1000, 2000, 5000, 5000, 5000, 5000, 5000, 5000])
  .configureLogging(LogLevel.Warning)
  .build();

const attemptsToReachTheDesk = 15;
const startedAt = Date.now();
const received = { Snapshot: 0, Delta: 0 };
let lastMessage: BoardMessage | undefined;
let lastReceivedAt: number | undefined;
let longestGapMilliseconds = 0;
let reconnections = 0;
let subscription: { dispose(): void } | undefined;

const subscribe = () => {
  subscription?.dispose();
  subscription = connection.stream("StreamTheoreticalValues", underlyingSymbol, expiryDate).subscribe({
    next: (message: BoardMessage) => {
      const now = Date.now();
      if (lastReceivedAt !== undefined) {
        longestGapMilliseconds = Math.max(longestGapMilliseconds, now - lastReceivedAt);
      }
      lastReceivedAt = now;
      received[message.Kind === "Snapshot" ? "Snapshot" : "Delta"] += 1;
      lastMessage = message;
    },
    error: () => {},
    complete: () => {},
  });
};

connection.onreconnected(() => {
  reconnections += 1;
  subscribe();
});
await startedWithin(() => connection.start(), attemptsToReachTheDesk);
subscribe();
await waitFor(Number(durationSeconds) * 1000);
subscription?.dispose();
await connection.stop();

const gaps = gapsOf({ startedAt, endedAt: Date.now(), lastReceivedAt, longestGapMilliseconds });
console.log(
  JSON.stringify({
    snapshots: received.Snapshot,
    deltas: received.Delta,
    reconnections,
    ...gaps,
    sequence: lastMessage?.Sequence ?? null,
    spot: lastMessage?.SpotPrice ?? null,
    spotIsStale: lastMessage?.IsSpotStale ?? null,
    pricingParametersVersion: lastMessage?.PricingParametersVersion ?? null,
  }),
);
const verdict = streamVerdict(lastMessage !== undefined, gaps, maximumGapSeconds === "" ? undefined : Number(maximumGapSeconds));
if (verdict.problem) {
  console.error(verdict.problem);
}
process.exitCode = verdict.exitCode;
