import { sleep } from "k6";
import exec from "k6/execution";
import http from "k6/http";
import { Counter, Trend } from "k6/metrics";
import type { Options } from "k6/options";
import { type DeskSession, signIn } from "./deskSession.ts";

const deskUrl = __ENV.DESK_URL ?? "https://pricing.localtest.me:8443";
const assistedTraders = Number(__ENV.ASSISTED_TRADERS ?? "10");
const lastTrader = Number(__ENV.LAST_ASSISTED_TRADER ?? "200");
const durationSeconds = Number(__ENV.DURATION_SECONDS ?? "60");
const underlyingSymbol = __ENV.UNDERLYING ?? "BTC";
const longestAnswer = "30s";
const assistantUrl = `${deskUrl}/api/trader-agent/assistant`;
const readTheSpot = `describe_spot ${JSON.stringify({ underlyingSymbol })}`;

const answerDuration = new Trend("desk_assistant_answer_duration", true);
const lookDuration = new Trend("desk_assistant_look_duration", true);
const answers = new Counter("desk_assistant_answers");
const looks = new Counter("desk_assistant_looks");
const failures = new Counter("desk_assistant_failures");

export const options: Options = {
  insecureSkipTLSVerify: true,
  noCookiesReset: true,
  scenarios: {
    assistedTraders: {
      executor: "constant-vus",
      vus: assistedTraders,
      duration: `${durationSeconds}s`,
      gracefulStop: longestAnswer,
    },
  },
  thresholds: {
    desk_assistant_failures: ["count==0"],
    desk_assistant_answers: ["count>0"],
    desk_assistant_looks: ["count>0"],
  },
};

let session: DeskSession | null = null;

function signedInAs(trader: number): DeskSession {
  const name = `load-trader-${String(trader).padStart(3, "0")}`;
  const signedIn = signIn(deskUrl, name, name);
  if (typeof signedIn === "string") {
    failures.add(1);
    throw new Error(signedIn);
  }
  return signedIn;
}

function follow({ jar }: DeskSession, asked: "questions" | "looks", request: object) {
  return http.post(`${assistantUrl}/${asked}`, JSON.stringify(request), {
    jar,
    headers: { "X-CSRF": "1", "Content-Type": "application/json", Accept: "text/event-stream" },
    tags: { name: `assistant ${asked}` },
    timeout: longestAnswer,
  });
}

function fail(asked: string, status: number, body: string) {
  failures.add(1, { asked });
  console.warn(`assistant ${asked}: HTTP ${status} ${body.slice(0, 200)}`);
}

export function setup(): { secondsBetweenLooks: number } {
  const signedIn = signedInAs(lastTrader);
  const status = http.get(assistantUrl, { jar: signedIn.jar, headers: { "X-CSRF": "1" } });
  const { isOn, secondsBetweenLooks } =
    status.status === 200
      ? (status.json() as { isOn: boolean; secondsBetweenLooks: number })
      : { isOn: false, secondsBetweenLooks: 0 };
  if (!isOn || secondsBetweenLooks === 0) {
    throw new Error("The assistant of this desk is off or does not watch the desk");
  }
  const answer = follow(signedIn, "questions", { text: readTheSpot });
  if (!String(answer.body).includes("Simulated model")) {
    throw new Error("The assistant of this desk asks a real model, whose answers are billed: no load is sent to it");
  }
  return { secondsBetweenLooks };
}

export default function askAndWatch({ secondsBetweenLooks }: { secondsBetweenLooks: number }) {
  session ??= signedInAs(lastTrader + 1 - exec.vu.idInTest);
  const look = follow(session, "looks", { language: "fr" });
  if (look.status === 200) {
    looks.add(1);
    lookDuration.add(look.timings.duration);
  } else {
    fail("look", look.status, String(look.body));
  }
  const answer = follow(session, "questions", { text: readTheSpot });
  const body = String(answer.body);
  if (answer.status === 200 && body.includes('"ending":"Answered"')) {
    answers.add(1);
    answerDuration.add(answer.timings.duration);
  } else {
    fail("question", answer.status, body);
  }
  sleep(secondsBetweenLooks);
}
