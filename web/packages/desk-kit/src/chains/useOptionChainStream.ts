import type { ISubscription } from "@microsoft/signalr";
import { useEffect, useState } from "react";
import { optionChainConnection, streamFromOptionChainHub } from "./optionChainHub";
import type { SharedHubConnection } from "./sharedHubConnection";
import { applyTraderBoardMessage, type TraderBoard, type TraderBoardMessage } from "./traderBoard";
import { useAnimationFrameState } from "./useAnimationFrameState";

export type ChainSelection = { underlyingSymbol: string; expiryDate: string };

export type StreamStatus = "connecting" | "streaming" | "reconnecting" | "disconnected";

export type ShownStreamStatus = StreamStatus | "noChain";

export function useOptionChainStream(
  selection: ChainSelection | null,
  hub: SharedHubConnection = optionChainConnection,
) {
  const [board, setBoard] = useAnimationFrameState<TraderBoard | null>(null);
  const [status, setStatus] = useState<StreamStatus>("disconnected");

  useEffect(() => {
    if (selection === null) {
      return;
    }
    setBoard(null);
    let isWatched = true;
    let subscription: ISubscription<TraderBoardMessage> | null = null;
    let appliedBoard: TraderBoard | null = null;

    const subscribeToChain = () => {
      hub
        .connected()
        .then((connection) => {
          if (!isWatched) {
            return;
          }
          subscription?.dispose();
          appliedBoard = null;
          subscription = streamFromOptionChainHub(
            connection,
            "StreamTheoreticalValues",
            selection.underlyingSymbol,
            selection.expiryDate,
          ).subscribe({
            next: (message) => {
              const application = applyTraderBoardMessage(appliedBoard, message);
              if ("resynchronizationRequired" in application) {
                setStatus("reconnecting");
                queueMicrotask(subscribeToChain);
                return;
              }
              appliedBoard = application.board;
              setBoard(application.board);
              setStatus("streaming");
            },
            error: () => setStatus("reconnecting"),
            complete: () => setStatus("disconnected"),
          });
        })
        .catch(() => {
          if (isWatched) {
            setStatus("disconnected");
          }
        });
    };

    const stopListening = [
      hub.onReconnecting(() => setStatus("reconnecting")),
      hub.onReconnected(subscribeToChain),
      hub.onClosed(() => setStatus("disconnected")),
    ];
    setStatus("connecting");
    subscribeToChain();

    return () => {
      isWatched = false;
      subscription?.dispose();
      for (const stop of stopListening) {
        stop();
      }
    };
  }, [selection, setBoard, hub]);

  return { board, status };
}
