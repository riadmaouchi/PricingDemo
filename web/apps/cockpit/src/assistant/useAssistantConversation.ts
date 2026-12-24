import { useQueryClient } from "@tanstack/react-query";
import { useCallback, useEffect, useReducer, useRef } from "react";
import { askAssistant } from "./assistantAnswers";
import { conversationAfter } from "./assistantConversation";
import { type AssistantStatus, assistantStatusKey } from "./useAssistantStatus";

export function useAssistantConversation() {
  const queryClient = useQueryClient();
  const [exchanges, change] = useReducer(conversationAfter, []);
  const answering = useRef<AbortController | null>(null);

  useEffect(() => () => answering.current?.abort(), []);

  const ask = useCallback(
    async (question: string) => {
      if (answering.current !== null) {
        return;
      }
      const stop = new AbortController();
      answering.current = stop;
      change({ kind: "asked", question });
      try {
        await askAssistant(
          question,
          (event) => {
            change(event);
            if (event.kind === "ended") {
              queryClient.setQueryData<AssistantStatus>(
                assistantStatusKey,
                (known) => known && { ...known, tokensSpentToday: event.tokensSpentToday },
              );
            }
          },
          stop.signal,
        );
        change({ kind: "interrupted", ending: "Unreachable" });
      } catch {
        change({ kind: "interrupted", ending: stop.signal.aborted ? "Stopped" : "Unreachable" });
      } finally {
        answering.current = null;
      }
    },
    [queryClient],
  );
  const stop = useCallback(() => answering.current?.abort(), []);

  return { exchanges, ask, stop };
}
