import { useDeskFormatters, useDeskLanguage } from "@pricing/desk-kit/i18n/deskLanguage";
import { useId, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import {
  type ActionAutonomy,
  type ActionSetting,
  autonomiesOpenedFor,
  boundOf,
  type SettingChange,
  type SettingChanges,
  settingsToSend,
} from "./chosenSettings";
import type { AssistantActions } from "./useAssistantActions";
import "./AssistantSettings.css";

function SettingOfAnAction({
  setting,
  change,
  onChange,
}: Readonly<{ setting: ActionSetting; change: SettingChange; onChange: (change: SettingChange) => void }>) {
  const { t } = useTranslation();
  const { amount } = useDeskFormatters();
  const { language } = useDeskLanguage();
  const id = useId();
  const autonomy = change.autonomy ?? setting.autonomy;
  return (
    <div className="assistant-setting">
      <label htmlFor={id}>{t(`assistant.settings.actions.${setting.action}`)}</label>
      <select
        id={id}
        value={autonomy}
        onChange={(event) => onChange({ ...change, autonomy: event.target.value as ActionAutonomy })}
      >
        {autonomiesOpenedFor(setting).map((opened) => (
          <option key={opened} value={opened}>
            {t(`assistant.settings.autonomies.${opened}`)}
          </option>
        ))}
      </select>
      {autonomy === "Bounded" && (
        <div className="assistant-setting-bound">
          <label htmlFor={`${id}-bound`}>
            {t("assistant.settings.bound", { most: amount.format(setting.mostBound) })}
          </label>
          <Input
            id={`${id}-bound`}
            inputMode="decimal"
            value={change.typedBound ?? amount.format(setting.bound)}
            aria-invalid={boundOf(setting, change, language) === null}
            onChange={(event) => onChange({ ...change, typedBound: event.target.value })}
          />
        </div>
      )}
    </div>
  );
}

export function AssistantSettings({ actions }: Readonly<{ actions: AssistantActions }>) {
  const { t } = useTranslation();
  const { language } = useDeskLanguage();
  const [changes, setChanges] = useState<SettingChanges>({});
  const chosen = settingsToSend(actions.settings, changes, language);
  const hasChanges = Object.keys(changes).length > 0;

  return (
    <details className="assistant-settings">
      <summary>{t("assistant.settings.title")}</summary>
      <form
        onSubmit={(event) => {
          event.preventDefault();
          if (chosen !== null) {
            actions.choose(chosen, () => setChanges({}));
          }
        }}
      >
        {actions.settings.map((setting) => (
          <SettingOfAnAction
            key={setting.action}
            setting={setting}
            change={changes[setting.action] ?? {}}
            onChange={(change) => setChanges((current) => ({ ...current, [setting.action]: change }))}
          />
        ))}
        {actions.hasRefusedSettings && <p role="alert">{t("assistant.settings.refused")}</p>}
        <Button type="submit" size="sm" disabled={!hasChanges || chosen === null || actions.isChoosing}>
          {t("assistant.settings.save")}
        </Button>
      </form>
    </details>
  );
}
