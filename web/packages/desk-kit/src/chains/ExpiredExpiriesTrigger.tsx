import type { ComponentPropsWithRef } from "react";
import { useTranslation } from "react-i18next";

type ExpiredExpiriesTriggerProps = ComponentPropsWithRef<"button"> & {
  label: string;
  isActive: boolean;
  count: number;
};

export function ExpiredExpiriesTrigger({ label, isActive, count, ...button }: Readonly<ExpiredExpiriesTriggerProps>) {
  const { t } = useTranslation();
  return (
    <button
      type="button"
      className={`expiry-tab expiry-tab--expired h-full${isActive ? " expiry-tab--active" : ""}`}
      {...button}
    >
      <span className="expiry-tab-date">{label}</span>{" "}
      <span className="expiry-tab-countdown">{t("expiries.expiredCount", { count })}</span>
    </button>
  );
}
