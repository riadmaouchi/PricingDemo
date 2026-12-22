import { ChevronDownIcon, SlidersHorizontalIcon } from "lucide-react";
import type { ComponentPropsWithRef } from "react";
import { useTranslation } from "react-i18next";

type PricingParametersTriggerProps = ComponentPropsWithRef<"button"> & { version: number };

export function PricingParametersTrigger({ version, ...button }: Readonly<PricingParametersTriggerProps>) {
  const { t } = useTranslation();
  return (
    <button
      type="button"
      className="ticker-item ticker-item--action"
      title={t("parameters.open")}
      data-testid="pricing-parameters-trigger"
      {...button}
    >
      <span className="ticker-label">{t("board.parameters")}</span>{" "}
      <span className="ticker-value ticker-value--action">
        <SlidersHorizontalIcon aria-hidden="true" />v{version}
        <ChevronDownIcon aria-hidden="true" />
      </span>
    </button>
  );
}
