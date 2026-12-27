import { useQueryClient } from "@tanstack/react-query";
import { useCallback, useEffect, useReducer, useRef } from "react";
import { type AnswerEvent, answerTo, lookAtTheDesk, type TraderFocus } from "./assistantAnswers";
import { conversationAfter } from "./assistantConversation";
import { type AssistantStatus, assistantStatusKey } from "./useAssistantStatus";

export function useAssistantConversation() {
  const queryClient = useQueryClient();
  const [exchanges, change] = useReducer(conversationAfter, []);
  const answering = useRef<AbortController | null>(null);
  const looking = useRef<AbortController | null>(null);

  useEffect(
    () => () => {
      answering.current?.abort();
      looking.current?.abort();
    },
    [],
  );

  const follow = useCallback(
    (event: AnswerEvent) => {
      change(event);
      if (event.kind === "ended") {
        queryClient.setQueryData<AssistantStatus>(
          assistantStatusKey,
          (known) => known && { ...known, tokensSpentToday: event.tokensSpentToday },
        );
      }
    },
    [queryClient],
  );

  const ask = useCallback(
    async (question: string) => {
      if (answering.current !== null) {
        return;
      }
      looking.current?.abort();
      const stop = new AbortController();
      answering.current = stop;
      change({ kind: "asked", question });
      try {
        await answerTo(question)(follow, stop.signal);
        change({ kind: "interrupted", ending: "Unreachable" });
      } catch {
        change({ kind: "interrupted", ending: stop.signal.aborted ? "Stopped" : "Unreachable" });
      } finally {
        answering.current = null;
      }
    },
    [follow],
  );

  const look = useCallback(
    async (focus: TraderFocus) => {
      if (answering.current !== null || looking.current !== null) {
        return;
      }
      const stop = new AbortController();
      looking.current = stop;
      const hasSeen = () => answering.current === stop;
      try {
        await lookAtTheDesk(focus)((event) => {
          if (event.kind === "seen") {
            looking.current = null;
            answering.current = stop;
          }
          follow(event);
        }, stop.signal);
        if (hasSeen()) {
          change({ kind: "interrupted", ending: "Unreachable" });
        }
      } catch {
        if (hasSeen()) {
          change({ kind: "interrupted", ending: stop.signal.aborted ? "Stopped" : "Unreachable" });
        }
      } finally {
        if (hasSeen()) {
          answering.current = null;
        } else if (looking.current === stop) {
          looking.current = null;
        }
      }
    },
    [follow],
  );
  const stop = useCallback(() => answering.current?.abort(), []);

  return { exchanges, ask, look, stop };
}
