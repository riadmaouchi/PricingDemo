import { invokeOnOptionChainHub, optionChainConnection } from "@pricing/desk-kit/chains/optionChainHub";
import { readFromGateway } from "@pricing/desk-kit/gateway/gatewayRequests";
import { useDeskQuoteRequests } from "@pricing/desk-kit/quotes/deskQuoteRequests";
import { useDeskClock } from "@pricing/desk-kit/shell/deskClock";
import type { HeldDeskMarksMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { startOfTheDay } from "../analysis/dayFigures";
import { deskResultBetweenPath, type UnderlyingResult } from "../analysis/deskResult";
import { type SettledRequest, settledRequestsSincePath } from "../analysis/settledRequests";
import type { UnderlyingPricingParameters } from "../chains/pricingParameters";
import { type EconomicCalendar, economicCalendarPath, type VenueNews, venueNewsPathOf } from "../news/marketNews";
import { allPricingParametersPath } from "../parameters/marketReturn";
import { type DeskPosition, deskPositionsPath } from "../positions/positionMarks";
import { endOfThePreviousSession, keptDeskSession } from "../shell/deskSession";
import { takingOverOf } from "./takingOver";

const refreshInMilliseconds = 30_000;

async function readHeldMarks(): Promise<HeldDeskMarksMessage[]> {
  const parameters = await readFromGateway<UnderlyingPricingParameters[]>(allPricingParametersPath);
  const connection = await optionChainConnection.connected();
  const marks = await Promise.all(
    parameters.map(({ underlyingSymbol }) =>
      invokeOnOptionChainHub(connection, "DescribeHeldDeskMarks", underlyingSymbol),
    ),
  );
  return marks.flat();
}

const unlessUnavailable = <Answer>(reading: Promise<Answer>) => reading.catch(() => null);

export function useTakingOver() {
  const clock = useDeskClock();
  const desk = useDeskQuoteRequests();
  const [{ since, isKnown }] = useState(() => {
    const now = clock.now();
    const ended = endOfThePreviousSession(keptDeskSession(), now);
    return { since: ended ?? startOfTheDay(now), isKnown: ended !== null };
  });
  const reading = useQuery({
    queryKey: ["taking-over", since],
    refetchInterval: refreshInMilliseconds,
    queryFn: async () => {
      const now = clock.now();
      const [quoting, requests, positions, results, hedgeResult, marks, calendar, news] = await Promise.all([
        desk.describeDesk(),
        readFromGateway<SettledRequest[]>(settledRequestsSincePath(since)),
        readFromGateway<DeskPosition[]>(deskPositionsPath()),
        unlessUnavailable(readFromGateway<UnderlyingResult[]>(deskResultBetweenPath(since, now))),
        unlessUnavailable(desk.describeHedgeResult(since)),
        unlessUnavailable(readHeldMarks()),
        unlessUnavailable(readFromGateway<EconomicCalendar>(economicCalendarPath)),
        unlessUnavailable(readFromGateway<VenueNews>(venueNewsPathOf(null))),
      ]);
      const readings = { desk: quoting, requests, positions, results, hedgeResult, marks, calendar, news };
      return { readAt: now, takingOver: takingOverOf(readings, since, now) };
    },
  });
  return { since, isKnown, reading };
}
