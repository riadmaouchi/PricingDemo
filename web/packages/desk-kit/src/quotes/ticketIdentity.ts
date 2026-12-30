import type { QuotedOptionRequest } from "./quoteStreams";

const legsShownBy = (option: QuotedOptionRequest) =>
  (option.strategy?.legs ?? []).map((leg) => `${leg.direction} ${leg.ratio} ${leg.optionId}`).join("|");

export const ticketKeyOf = (option: QuotedOptionRequest) =>
  [option.optionId, legsShownBy(option), option.asked?.contracts ?? ""].join("/");

export function staysOnTheSameTicket(current: QuotedOptionRequest, next: QuotedOptionRequest): boolean {
  return (
    current.optionId === next.optionId &&
    legsShownBy(current) === legsShownBy(next) &&
    (next.asked === undefined || next.asked.contracts === current.asked?.contracts)
  );
}
