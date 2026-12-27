import type { ChainSelection } from "@pricing/desk-kit/chains/useOptionChainStream";
import { antiForgeryHeaders, GatewayRequestError } from "@pricing/desk-kit/gateway/gatewayRequests";
import { EventSourceParserStream } from "eventsource-parser/stream";
import { assistantPath } from "./useAssistantStatus";

export const longestQuestion = 4_000;

export const answerEndings = [
  "Answered",
  "CutShort",
  "DeclinedByTheModel",
  "DailyTokensSpent",
  "TooManyReadings",
  "TooSlow",
  "AlreadyAnswering",
  "ModelUnavailable",
] as const;

export type AnswerEnding = (typeof answerEndings)[number];

export const deskEventKinds = [
  "ExposureNearItsLimit",
  "VenueWentSilent",
  "RequestOpened",
  "DeskMarksAboutToEnd",
  "VenuesCrossed",
  "EdgeBeyondTheThreshold",
] as const;

export type DeskEventKind = (typeof deskEventKinds)[number];

export type AnswerEvent =
  | { kind: "seen"; events: readonly DeskEventKind[] }
  | { kind: "text"; text: string }
  | { kind: "reading"; reading: string }
  | { kind: "ended"; ending: AnswerEnding; tokensSpentToday: number };

type AnswerEventWire = {
  text?: string | null;
  reading?: string | null;
  ending?: string | null;
  tokensSpentToday?: number | null;
  events?: readonly { kind: string }[] | null;
};

function answerEventOf(kind: string | undefined, data: string): AnswerEvent | null {
  const wire = JSON.parse(data) as AnswerEventWire;
  switch (kind) {
    case "seen":
      return { kind, events: deskEventKinds.filter((known) => wire.events?.some((event) => event.kind === known)) };
    case "text":
      return { kind, text: wire.text ?? "" };
    case "reading":
      return { kind, reading: wire.reading ?? "" };
    case "ended":
      return {
        kind,
        ending: answerEndings.find((ending) => ending === wire.ending) ?? "CutShort",
        tokensSpentToday: wire.tokensSpentToday ?? 0,
      };
    default:
      return null;
  }
}

type AnswerFollowing = (onEvent: (event: AnswerEvent) => void, signal: AbortSignal) => Promise<void>;

export const answerTo =
  (question: string): AnswerFollowing =>
  (onEvent, signal) =>
    followAnswer("questions", { text: question }, onEvent, signal);

export type TraderFocus = {
  language: string;
  chains: readonly ChainSelection[];
  signalThresholdInTicks: number;
};

export const lookAtTheDesk =
  (focus: TraderFocus): AnswerFollowing =>
  (onEvent, signal) =>
    followAnswer("looks", focus, onEvent, signal);

async function followAnswer(
  asked: "questions" | "looks",
  body: object,
  onEvent: (event: AnswerEvent) => void,
  signal: AbortSignal,
): Promise<void> {
  const path = `${assistantPath}/${asked}`;
  const response = await fetch(path, {
    method: "POST",
    headers: { ...antiForgeryHeaders, "Content-Type": "application/json", Accept: "text/event-stream" },
    credentials: "same-origin",
    body: JSON.stringify(body),
    signal,
  });
  if (!response.ok || response.body === null) {
    throw new GatewayRequestError(response.status, path);
  }
  const events = response.body
    .pipeThrough(new TextDecoderStream() as ReadableWritablePair<string, Uint8Array>)
    .pipeThrough(new EventSourceParserStream())
    .getReader();
  for (let next = await events.read(); !next.done; next = await events.read()) {
    const event = answerEventOf(next.value.event, next.value.data);
    if (event !== null) {
      onEvent(event);
    }
  }
}
