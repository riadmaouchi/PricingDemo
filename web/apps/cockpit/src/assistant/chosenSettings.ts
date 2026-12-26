import type { DeskLanguage } from "@pricing/desk-kit/i18n/deskLanguage";
import { amountToWire } from "@pricing/desk-kit/quotes/quoteStreams";
import type { ProposedAction } from "./proposalDecisions";

const autonomies = ["Off", "Propose", "Bounded", "Auto"] as const;

export type ActionAutonomy = (typeof autonomies)[number];

export type ActionSetting = {
  action: ProposedAction;
  autonomy: ActionAutonomy;
  bound: number;
  mostAutonomy: ActionAutonomy;
  mostBound: number;
};

export type SettingChange = { autonomy?: ActionAutonomy; typedBound?: string };

export type SettingChanges = Partial<Record<ProposedAction, SettingChange>>;

export type SentSetting = Pick<ActionSetting, "action" | "autonomy" | "bound">;

export function autonomiesOpenedFor({ mostAutonomy, mostBound }: ActionSetting): ActionAutonomy[] {
  return autonomies
    .slice(0, autonomies.indexOf(mostAutonomy) + 1)
    .filter((autonomy) => autonomy !== "Bounded" || mostBound > 0);
}

export function boundOf(setting: ActionSetting, change: SettingChange, language: DeskLanguage): number | null {
  if ((change.autonomy ?? setting.autonomy) !== "Bounded" || change.typedBound === undefined) {
    return setting.bound;
  }
  const bound = amountToWire(change.typedBound, language);
  return bound === null || Number(bound) > setting.mostBound ? null : Number(bound);
}

export function settingsToSend(
  settings: readonly ActionSetting[],
  changes: SettingChanges,
  language: DeskLanguage,
): SentSetting[] | null {
  const sent = settings.flatMap((setting) => {
    const change = changes[setting.action] ?? {};
    const bound = boundOf(setting, change, language);
    return bound === null ? [] : [{ action: setting.action, autonomy: change.autonomy ?? setting.autonomy, bound }];
  });
  return sent.length === settings.length ? sent : null;
}
