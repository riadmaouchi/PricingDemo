import exec from "k6/execution";
import { Counter, Rate, Trend } from "k6/metrics";
import type { Options } from "k6/options";
import { setTimeout } from "k6/timers";
import { DeskHub } from "./deskHub.ts";
import { phaseOf } from "./deskPhases.ts";
import { type DeskSession, listedExpiriesOf, signIn } from "./deskSession.ts";
import { describedValue, type PackedValue } from "./messagePack.ts";

type LoadBudget = {
  signInMillisecondsP95: number;
  firstSnapshotMillisecondsP95: number;
  boardUpdateGapMillisecondsP99: number;
  boardMessageBytesP95: number;
  firstQuoteMillisecondsP95: number;
  acceptanceMillisecondsP95: number;
  minimumAcceptedRate: number;
};

type Board = { [key: string]: PackedValue };

const budget = JSON.parse(open("./load-budget.json")) as LoadBudget;
const presenceReportSeconds = 15;
const deskUrl = __ENV.DESK_URL ?? "https://pricing.localtest.me:8443";
const traders = Number(__ENV.TRADERS ?? "50");
const rampSeconds = Number(__ENV.RAMP_SECONDS ?? "60");
const holdSeconds = Number(__ENV.HOLD_SECONDS ?? "120");
const sessionSeconds = Number(__ENV.SESSION_SECONDS ?? "90");
const chainsPerTrader = Number(__ENV.CHAINS_PER_TRADER ?? "3");
const clientEvery = Number(__ENV.CLIENT_EVERY ?? "4");
const requestEverySeconds = Number(__ENV.REQUEST_EVERY_SECONDS ?? "10");
const runsBacktests = __ENV.RUNS_BACKTESTS === "1";
const underlyingSymbol = __ENV.UNDERLYING ?? "BTC";

const signInDuration = new Trend("desk_sign_in_duration", true);
const firstSnapshot = new Trend("desk_board_first_snapshot", true);
const boardUpdateGap = new Trend("desk_board_update_gap", true);
const boardMessages = new Counter("desk_board_messages");
const boardMessageBytes = new Trend("desk_board_message_bytes");
const sequenceBreaks = new Counter("desk_board_sequence_breaks");
const firstQuote = new Trend("desk_rfs_first_quote", true);
const acceptance = new Trend("desk_rfs_acceptance", true);
const accepted = new Rate("desk_rfs_accepted");
const requestsForStream = new Counter("desk_rfs_requests");
const failures = new Counter("desk_failures");

function thresholdsOf(metric: string, threshold: string): Record<string, string[]> {
  const phases = runsBacktests ? ["quiet", "backtests"] : [];
  return Object.fromEntries(
    [metric, ...phases.map((phase) => `${metric}{phase:${phase}}`)].map((name) => [name, [threshold]]),
  );
}

function phaseNow(): { phase: string } {
  const elapsedSeconds = (Date.now() - exec.scenario.startTime) / 1000;
  return { phase: phaseOf(elapsedSeconds, { rampSeconds, holdSeconds, runsBacktests }) };
}

export const options: Options = {
  insecureSkipTLSVerify: true,
  noCookiesReset: true,
  summaryTrendStats: ["avg", "min", "med", "max", "p(90)", "p(95)", "p(99)"],
  scenarios: {
    traders: {
      executor: "ramping-vus",
      startVUs: 0,
      stages: [
        { duration: `${rampSeconds}s`, target: traders },
        { duration: `${holdSeconds}s`, target: traders },
      ],
      gracefulRampDown: `${sessionSeconds + 10}s`,
      gracefulStop: `${sessionSeconds + 10}s`,
    },
  },
  thresholds: {
    desk_failures: ["count==0"],
    desk_board_sequence_breaks: ["count==0"],
    desk_board_messages: ["count>0"],
    desk_sign_in_duration: [`p(95)<${budget.signInMillisecondsP95}`],
    desk_board_first_snapshot: [`p(95)<${budget.firstSnapshotMillisecondsP95}`],
    ...thresholdsOf("desk_board_update_gap", `p(99)<${budget.boardUpdateGapMillisecondsP99}`),
    desk_board_message_bytes: [`p(95)<=${budget.boardMessageBytesP95}`],
    ...thresholdsOf("desk_rfs_first_quote", `p(95)<${budget.firstQuoteMillisecondsP95}`),
    ...thresholdsOf("desk_rfs_acceptance", `p(95)<${budget.acceptanceMillisecondsP95}`),
    desk_rfs_accepted: [`rate>=${budget.minimumAcceptedRate}`],
  },
};

let session: DeskSession | null = null;
let expiries: string[] = [];

const reportedFailures = new Set<string>();

function fail(failure: string) {
  const reason = failure.slice(0, 120);
  failures.add(1, { failure: reason });
  if (!reportedFailures.has(reason)) {
    reportedFailures.add(reason);
    console.warn(`${traderName()}: ${reason}`);
  }
}

function traderName(): string {
  return `load-trader-${String(exec.vu.idInTest).padStart(3, "0")}`;
}

function nearestCallOf(board: Board): { optionId: string; strike: number } | null {
  const composition = board.Composition as { OptionIds: string[]; IsCall: boolean[]; Strikes: number[] } | null;
  const spot = Number(board.SpotPrice);
  if (!composition) {
    return null;
  }
  let nearest: { optionId: string; strike: number } | null = null;
  composition.OptionIds.forEach((optionId, index) => {
    const strike = composition.Strikes[index] ?? 0;
    if (composition.IsCall[index] && (nearest === null || Math.abs(strike - spot) < Math.abs(nearest.strike - spot))) {
      nearest = { optionId, strike };
    }
  });
  return nearest;
}

function watchChain(hub: DeskHub, expiryDate: string, boards: Map<string, Board>) {
  const subscribedAt = Date.now();
  let lastAt: number | null = null;
  let lastSequence: number | null = null;
  hub.stream(
    "StreamTheoreticalValues",
    [underlyingSymbol, expiryDate],
    (item, byteCount) => {
      const board = item as Board;
      boardMessageBytes.add(byteCount, { kind: describedValue(board.Kind) });
      const now = Date.now();
      if (lastAt === null) {
        firstSnapshot.add(now - subscribedAt);
      } else {
        boardUpdateGap.add(now - lastAt, phaseNow());
      }
      lastAt = now;
      boardMessages.add(1);
      if (board.Kind === "Delta" && lastSequence !== null && board.BaseSequence !== lastSequence) {
        sequenceBreaks.add(1);
      }
      lastSequence = Number(board.Sequence);
      if (board.Kind === "Snapshot") {
        boards.set(expiryDate, board);
      }
    },
    (error) => {
      if (error) {
        fail(`chain ${expiryDate}: ${error}`);
      }
    },
  );
}

function requestForStream(hub: DeskHub, expiryDate: string, board: Board, hits: boolean) {
  const option = nearestCallOf(board);
  if (!option) {
    return;
  }
  const requestedAt = Date.now();
  requestsForStream.add(1);
  hub.invoke(
    "RequestStream",
    [option.optionId, underlyingSymbol, expiryDate, String(option.strike), "Call", "1"],
    (error, result) => {
      if (error) {
        fail(`request for stream: ${error}`);
        return;
      }
      const requestId = describedValue((result as Board).RequestId);
      let isPriced = false;
      hub.stream(
        "WatchStream",
        [requestId],
        (item) => {
          const view = item as Board;
          if (isPriced || view.Status !== "Streaming" || view.Ask === null) {
            return;
          }
          isPriced = true;
          firstQuote.add(Date.now() - requestedAt, phaseNow());
          if (!hits) {
            hub.invoke("Cancel", [requestId], (cancelError) => cancelError && fail(`cancel: ${cancelError}`));
            return;
          }
          const hitAt = Date.now();
          hub.invoke(
            "Accept",
            [requestId, Number(view.QuoteVersion), "Buy", describedValue(view.Ask)],
            (acceptError, outcome) => {
              if (acceptError) {
                fail(`accept: ${acceptError}`);
                return;
              }
              acceptance.add(Date.now() - hitAt, phaseNow());
              const isAccepted = (outcome as Board).IsAccepted === true;
              accepted.add(isAccepted);
              if (!isAccepted) {
                hub.invoke("Cancel", [requestId], () => {});
              }
            },
          );
        },
        () => {},
      );
    },
  );
}

export default function tradeOneSession() {
  if (session === null) {
    const startedAt = Date.now();
    const signedIn = signIn(deskUrl, traderName(), traderName());
    if (typeof signedIn === "string") {
      fail(signedIn);
      return;
    }
    signInDuration.add(Date.now() - startedAt);
    session = signedIn;
    expiries = listedExpiriesOf(
      deskUrl,
      session,
      underlyingSymbol,
      chainsPerTrader,
      new Date().toISOString().slice(0, 10),
    );
    if (expiries.length === 0) {
      fail(`no listed expiry of ${underlyingSymbol}`);
      return;
    }
  }

  const boards = new Map<string, Board>();
  const chains = new DeskHub(`${deskUrl}/hubs/option-chains`, session.jar, deskUrl, fail);
  for (const expiryDate of expiries) {
    watchChain(chains, expiryDate, boards);
  }

  const isClient = exec.vu.idInTest % clientEvery === 0;
  const reportsPresence = exec.vu.idInTest === 1;
  const quotes =
    isClient || reportsPresence ? new DeskHub(`${deskUrl}/hubs/quote-requests`, session.jar, deskUrl, fail) : null;
  if (quotes && reportsPresence) {
    for (let report = 0; report * presenceReportSeconds < sessionSeconds; report++) {
      setTimeout(() => quotes.invoke("ReportPresence", [], () => {}), report * presenceReportSeconds * 1000);
    }
  }
  if (quotes && isClient) {
    const requestCount = Math.floor(sessionSeconds / requestEverySeconds) - 1;
    for (let request = 1; request <= requestCount; request++) {
      setTimeout(
        () => {
          const expiryDate = expiries[request % expiries.length] ?? "";
          const board = boards.get(expiryDate);
          if (board) {
            requestForStream(quotes, expiryDate, board, request % 2 === 0);
          }
        },
        request * requestEverySeconds * 1000,
      );
    }
  }

  setTimeout(() => {
    chains.close();
    quotes?.close();
  }, sessionSeconds * 1000);
}
