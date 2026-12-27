import type { AnswerEnding, AnswerEvent, DeskEventKind } from "./assistantAnswers";

export type ExchangeEnding = AnswerEnding | "Stopped" | "Unreachable";

export type Exchange = {
  id: number;
  question: string;
  events?: readonly DeskEventKind[];
  readings: readonly string[];
  answer: string;
  ending: ExchangeEnding | null;
};

export type ConversationChange =
  { kind: "asked"; question: string } | AnswerEvent | { kind: "interrupted"; ending: "Stopped" | "Unreachable" };

function changeLast(exchanges: readonly Exchange[], change: (exchange: Exchange) => Exchange): readonly Exchange[] {
  const last = exchanges.at(-1);
  return last === undefined || last.ending !== null ? exchanges : [...exchanges.slice(0, -1), change(last)];
}

export function conversationAfter(exchanges: readonly Exchange[], change: ConversationChange): readonly Exchange[] {
  switch (change.kind) {
    case "asked":
      return [
        ...exchanges,
        { id: exchanges.length, question: change.question, readings: [], answer: "", ending: null },
      ];
    case "seen":
      return [
        ...exchanges,
        { id: exchanges.length, question: "", events: change.events, readings: [], answer: "", ending: null },
      ];
    case "text":
      return changeLast(exchanges, (last) => ({ ...last, answer: last.answer + change.text }));
    case "reading":
      return changeLast(exchanges, (last) =>
        last.readings.includes(change.reading) ? last : { ...last, readings: [...last.readings, change.reading] },
      );
    case "ended":
    case "interrupted":
      return changeLast(exchanges, (last) => ({ ...last, ending: change.ending }));
  }
}
