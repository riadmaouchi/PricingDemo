import type {
  DeskHedgeMessage,
  DeskLiftedHaltMessage,
  DeskQuotingMessage,
  HedgeResultMessage,
  HeldDeskMarksMessage,
} from "@pricing/desk-kit/wire/deskWire.generated";
import { type DeskResult, deskResultOf, type UnderlyingResult } from "../analysis/deskResult";
import { mostRequestsAnalysed, type SettledRequest } from "../analysis/settledRequests";
import type { VenueAnnouncement, VenueNews } from "../news/marketNews";
import { type EconomicCalendar, type EconomicEvent, eventsAheadOf } from "../news/marketNews";
import { type BookExpiry, bookExpiriesOf } from "../positions/bookRisk";
import { nearExpiryHorizonInDays } from "../positions/expiryWatch";
import type { DeskPosition } from "../positions/positionMarks";
import { type LimitUsage, limitUsagesOf } from "../quotes/limitUsage";

export type TakingOverReadings = {
  desk: DeskQuotingMessage;
  requests: readonly SettledRequest[];
  positions: readonly DeskPosition[];
  results: readonly UnderlyingResult[] | null;
  hedgeResult: HedgeResultMessage | null;
  marks: readonly HeldDeskMarksMessage[] | null;
  calendar: EconomicCalendar | null;
  news: VenueNews | null;
};

export type TakingOver = {
  traded: number;
  settled: number;
  isTruncated: boolean;
  positionsTraded: DeskPosition[];
  hedges: DeskHedgeMessage[];
  haltedSince: number | null;
  liftedHalts: DeskLiftedHaltMessage[];
  options: DeskResult | null;
  hedgeResult: number | null;
  limits: LimitUsage[];
  marks: (HeldDeskMarksMessage & { isEndingSoon: boolean })[] | null;
  expiries: BookExpiry[];
  events: EconomicEvent[] | null;
  announcements: VenueAnnouncement[] | null;
};

const dayInMilliseconds = 86_400_000;
export const marksEndingSoonInMilliseconds = 4 * 3_600_000;
const limitsShown = 5;

export function takingOverOf(readings: TakingOverReadings, since: number, now: number): TakingOver {
  const { desk, requests, positions, results, hedgeResult, marks, calendar, news } = readings;
  const happenedSince = (at: number) => at >= since;
  return {
    traded: requests.filter((request) => request.outcome === "Traded").length,
    settled: requests.length,
    isTruncated: requests.length >= mostRequestsAnalysed,
    positionsTraded: positions
      .filter((position) => position.lastTradedAt !== null && happenedSince(Date.parse(position.lastTradedAt)))
      .toSorted((left, right) => Date.parse(right.lastTradedAt ?? "") - Date.parse(left.lastTradedAt ?? "")),
    hedges: (desk.Hedges ?? []).filter((hedge) => happenedSince(hedge.ExecutedAtUnixMilliseconds)),
    haltedSince: desk.IsHalted ? desk.HaltedAtUnixMilliseconds : null,
    liftedHalts: (desk.LiftedHalts ?? []).filter((halt) => happenedSince(halt.LiftedAtUnixMilliseconds)),
    options: results && deskResultOf(results),
    hedgeResult: hedgeResult?.Result ? Number(hedgeResult.Result) : null,
    limits: limitUsagesOf(desk)
      .toSorted((left, right) => right.share - left.share)
      .slice(0, limitsShown),
    marks:
      marks
        ?.toSorted((left, right) => left.BackToTheMarketAtUnixMilliseconds - right.BackToTheMarketAtUnixMilliseconds)
        .map((held) => ({
          ...held,
          isEndingSoon: held.BackToTheMarketAtUnixMilliseconds - now <= marksEndingSoonInMilliseconds,
        })) ?? null,
    expiries: bookExpiriesOf(positions, now).filter(
      ({ countdown }) =>
        countdown.kind === "today" || (countdown.kind === "days" && countdown.days <= nearExpiryHorizonInDays),
    ),
    events:
      calendar &&
      eventsAheadOf(calendar, now).filter((event) => Date.parse(event.scheduledAt) - now <= dayInMilliseconds),
    announcements: news?.announcements.filter(({ publishedAt }) => happenedSince(Date.parse(publishedAt))) ?? null,
  };
}
