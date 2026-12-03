import { createRequire } from "node:module";

const require = createRequire(new URL("../web/package.json", import.meta.url));
const { HubConnectionBuilder, HttpTransportType, LogLevel } = require("@microsoft/signalr");
const { MessagePackHubProtocol } = require("@microsoft/signalr-protocol-msgpack");

const [deskUrl, cookie, underlyingSymbol, expiryDate, durationSeconds = "15", maximumGapSeconds = ""] = process.argv.slice(2);
const connection = new HubConnectionBuilder()
  .withUrl(`${deskUrl}/hubs/option-chains`, { headers: { Cookie: cookie }, transport: HttpTransportType.WebSockets, skipNegotiation: true })
  .withHubProtocol(new MessagePackHubProtocol())
  .withAutomaticReconnect([0, 500, 1000, 2000, 5000, 5000, 5000, 5000, 5000, 5000])
  .configureLogging(LogLevel.Warning)
  .build();

const startedAt = Date.now();
const received = { Snapshot: 0, Delta: 0 };
let lastMessage = null;
let lastReceivedAt = null;
let longestGapMilliseconds = 0;
let reconnections = 0;
let subscription = null;

const subscribe = () => {
  subscription?.dispose();
  subscription = connection.stream("StreamTheoreticalValues", underlyingSymbol, expiryDate).subscribe({
    next: (message) => {
      const now = Date.now();
      if (lastReceivedAt !== null) {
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
await connection.start();
subscribe();

await new Promise((resolve) => setTimeout(resolve, Number(durationSeconds) * 1000));
subscription?.dispose();
await connection.stop();

const silenceAtEndMilliseconds = lastReceivedAt === null ? Number.POSITIVE_INFINITY : Date.now() - lastReceivedAt;
longestGapMilliseconds = Math.max(longestGapMilliseconds, lastReceivedAt === null ? Date.now() - startedAt : 0);
const summary = {
  snapshots: received.Snapshot,
  deltas: received.Delta,
  reconnections,
  longestGapSeconds: Math.round(longestGapMilliseconds / 100) / 10,
  silenceAtEndSeconds: Math.round(silenceAtEndMilliseconds / 100) / 10,
  sequence: lastMessage?.Sequence ?? null,
  spot: lastMessage?.SpotPrice ?? null,
  spotIsStale: lastMessage?.IsSpotStale ?? null,
  pricingParametersVersion: lastMessage?.PricingParametersVersion ?? null,
};
console.log(JSON.stringify(summary));

if (lastMessage === null) {
  console.error("no theoretical values received");
  process.exit(1);
}
if (maximumGapSeconds !== "" && (summary.longestGapSeconds > Number(maximumGapSeconds) || summary.silenceAtEndSeconds > Number(maximumGapSeconds))) {
  console.error(`theoretical values interrupted for more than ${maximumGapSeconds} s`);
  process.exit(2);
}
