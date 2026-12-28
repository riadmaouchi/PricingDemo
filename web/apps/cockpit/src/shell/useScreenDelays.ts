import type { TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import { antiForgeryHeaders, readFromGateway } from "@pricing/desk-kit/gateway/gatewayRequests";
import { useDeskClock } from "@pricing/desk-kit/shell/deskClock";
import { useEffect, useRef } from "react";
import { gatewayClockLead, type ScreenDelay, screenDelaysOf } from "./screenDelays";

const measurementIntervalInMilliseconds = 5_000;

const readGatewayTime = async () =>
  (await readFromGateway<{ unixMilliseconds: number }>("/bff/clock")).unixMilliseconds;

function sendToGateway(delays: readonly ScreenDelay[]) {
  void fetch("/bff/screen-delays", {
    method: "POST",
    credentials: "same-origin",
    headers: { ...antiForgeryHeaders, "Content-Type": "application/json" },
    body: JSON.stringify(delays),
  }).catch(() => {});
}

export function useScreenDelays(board: TraderBoard | null, reportIntervalInMilliseconds = 30_000) {
  const clock = useDeskClock();
  const clockLead = useRef<number | null>(null);
  const previousBoard = useRef<TraderBoard | null>(null);
  const measuredAt = useRef(0);
  const pending = useRef<ScreenDelay[]>([]);
  const isFollowing = board !== null;

  useEffect(() => {
    if (!isFollowing) {
      return;
    }
    let isMounted = true;
    const correctTheClock = () =>
      gatewayClockLead(clock.now, readGatewayTime)
        .then((lead) => {
          if (isMounted) {
            clockLead.current = lead;
          }
        })
        .catch(() => {});
    void correctTheClock();
    const report = setInterval(() => {
      if (pending.current.length > 0) {
        sendToGateway(pending.current);
        pending.current = [];
      }
      void correctTheClock();
    }, reportIntervalInMilliseconds);
    return () => {
      isMounted = false;
      clearInterval(report);
    };
  }, [isFollowing, clock, reportIntervalInMilliseconds]);

  useEffect(() => {
    const previous = previousBoard.current;
    previousBoard.current = document.visibilityState === "visible" ? board : null;
    if (previousBoard.current === null || board === null) {
      return;
    }
    const frame = requestAnimationFrame(() => {
      const now = clock.now();
      if (clockLead.current === null || now - measuredAt.current < measurementIntervalInMilliseconds) {
        return;
      }
      const delays = screenDelaysOf(previous, board, now + clockLead.current);
      if (delays.length > 0) {
        measuredAt.current = now;
        pending.current.push(...delays);
      }
    });
    return () => cancelAnimationFrame(frame);
  }, [board, clock]);
}
