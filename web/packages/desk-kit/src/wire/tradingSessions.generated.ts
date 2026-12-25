export type TradingSession = {
  timeZone: string;
  opens: string;
  closes: string;
  closesOnShortDays: string;
  shortDays: readonly string[];
  holidays: readonly string[];
};

export const tradingSessionsByUnderlying: Readonly<Record<string, TradingSession>> = {
  SPX: { timeZone: "America/New_York", opens: "09:30", closes: "16:00", closesOnShortDays: "13:00", shortDays: ["2026-12-24", "2027-11-26", "2028-07-03", "2028-11-24", "2029-07-03", "2029-11-23", "2029-12-24"], holidays: ["2026-12-25", "2027-01-01", "2027-01-18", "2027-02-15", "2027-03-26", "2027-05-31", "2027-06-18", "2027-07-05", "2027-09-06", "2027-11-25", "2027-12-24", "2028-01-17", "2028-02-21", "2028-04-14", "2028-05-29", "2028-06-19", "2028-07-04", "2028-09-04", "2028-11-23", "2028-12-25", "2029-01-01", "2029-01-15", "2029-02-19", "2029-03-30", "2029-05-28", "2029-06-19", "2029-07-04", "2029-09-03", "2029-11-22", "2029-12-25"] },
};
