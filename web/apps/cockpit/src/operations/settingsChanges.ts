import type { DeskVolatilityMarks, PricingParametersRevision } from "../chains/pricingParameters";

type Change = { key: string; at: number; by: string; reason: string | null };

export type SettingsChange =
  | (Change & { kind: "parameters"; revision: PricingParametersRevision })
  | (Change & { kind: "marks"; expiryDate: string; atTheMoneyShift: number; skewShift: number });

export function settingsChangesOf(
  revisions: readonly PricingParametersRevision[],
  marks: readonly DeskVolatilityMarks[],
): SettingsChange[] {
  const parametersChanges = revisions.map((revision) => ({
    kind: "parameters" as const,
    key: `parameters|${revision.version}`,
    at: Date.parse(revision.changedAt),
    by: revision.changedBy,
    reason: revision.reason ?? null,
    revision,
  }));
  const marksChanges = marks.flatMap((ofExpiry) =>
    ofExpiry.Revisions.map((revision) => ({
      kind: "marks" as const,
      key: `marks|${ofExpiry.ExpiryDate}|${revision.Version}`,
      at: revision.ChangedAtUnixMilliseconds,
      by: revision.ChangedBy,
      reason: revision.Reason,
      expiryDate: ofExpiry.ExpiryDate,
      atTheMoneyShift: revision.AtTheMoneyShift,
      skewShift: revision.SkewShift,
    })),
  );
  return [...parametersChanges, ...marksChanges].sort((left, right) => right.at - left.at);
}
