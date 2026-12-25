export type OptionProduct = { expiryTime: string; timeZone: string };

export const productOfUnnamedUnderlyings: OptionProduct = { expiryTime: "08:00", timeZone: "Etc/UTC" };

export const productsByUnderlying: Readonly<Record<string, OptionProduct>> = {
  SPX: { expiryTime: "16:00", timeZone: "America/New_York" },
};
