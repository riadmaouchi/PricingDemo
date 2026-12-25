export type OptionProduct = {
  expiryTime: string;
  timeZone: string;
  expiryTimeOnShortDays?: string;
  shortDays?: readonly string[];
  contractMultiplier?: number;
};

export const productOfUnnamedUnderlyings: OptionProduct = { expiryTime: "08:00", timeZone: "Etc/UTC" };

export const productsByUnderlying: Readonly<Record<string, OptionProduct>> = {
  SPX: { expiryTime: "16:00", timeZone: "America/New_York", contractMultiplier: 100, expiryTimeOnShortDays: "13:00", shortDays: ["2026-12-24", "2027-11-26", "2028-07-03", "2028-11-24", "2029-07-03", "2029-11-23", "2029-12-24"] },
};
