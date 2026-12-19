import type { ComponentPropsWithRef } from "react";
import { useTranslation } from "react-i18next";

type SpotTickerButtonProps = ComponentPropsWithRef<"button"> & {
  direction: string;
  arrow: string;
  price: string;
};

export function SpotTickerButton({ direction, arrow, price, ...button }: Readonly<SpotTickerButtonProps>) {
  const { t } = useTranslation();
  return (
    <button
      type="button"
      className={`ticker-item ticker-spot ticker-spot--${direction}`}
      title={t("markets.openSpotIndex")}
      {...button}
    >
      <span className="ticker-label">{t("board.spot")}</span>
      <span className="ticker-value" data-testid="spot-price">
        {arrow}
        {price}
      </span>
    </button>
  );
}
