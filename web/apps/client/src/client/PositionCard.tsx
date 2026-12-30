import { addPortfolioMessages } from "../i18n/portfolioMessages";
import "./PositionCard.css";
import { expiresAt } from "@pricing/desk-kit/chains/expiryCalendar";
import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { chainNameOf } from "@pricing/desk-kit/i18n/optionNames";
import { positionPictureOf } from "@pricing/desk-kit/quotes/presetPictures";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import type { MarkedLine } from "./portfolioMarks";

addPortfolioMessages();

const pictureWidth = 56;
const pictureHeight = 20;
const millisecondsPerDay = 86_400_000;

export function daysLeftOf(underlyingSymbol: string, expiryDate: string, nowUnixMilliseconds: number): number | null {
  const left = expiresAt(underlyingSymbol, expiryDate) - nowUnixMilliseconds;
  return left > 0 ? Math.ceil(left / millisecondsPerDay) : null;
}

type PositionCardProps = {
  line: MarkedLine;
  now: number;
  onClose?: (() => void) | undefined;
  onRoll?: (() => void) | undefined;
};

export function PositionCard({ line, now, onClose, onRoll }: Readonly<PositionCardProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const name = `${chainNameOf(line.underlyingSymbol, line.expiryDate, formatters)} ${formatters.strike.format(line.strike)} ${t(`trades.rights.${line.right === "Put" ? "Put" : "Call"}`)}`;
  const daysLeft = line.isExpired ? null : daysLeftOf(line.underlyingSymbol, line.expiryDate, now);
  const path = positionPictureOf(
    line.right === "Put" ? "Put" : "Call",
    line.netContracts > 0 ? "Buy" : "Sell",
    pictureWidth,
    pictureHeight,
  );
  const price = (value: number | null) => (value === null ? "—" : formatters.price.format(value));
  const stateOf = () => {
    if (line.isExpired) {
      return t("trades.portfolio.expired");
    }
    return daysLeft === null ? t("trades.portfolio.live") : formatters.relativeTime.format(daysLeft, "day");
  };
  return (
    <li className={line.isExpired ? "position-card position-card--expired" : "position-card"}>
      <article aria-label={name}>
        <header className="position-card-header">
          <span className="position-card-name">{name}</span>
          <span className="position-card-state">{stateOf()}</span>
        </header>
        <svg
          className="position-card-payoff"
          viewBox={`0 0 ${pictureWidth} ${pictureHeight}`}
          width={pictureWidth}
          height={pictureHeight}
          aria-hidden="true"
          focusable="false"
        >
          <path d={path} />
        </svg>
        <dl className="position-card-figures">
          <div>
            <dt>{t("trades.portfolio.contracts")}</dt>
            <dd>
              {line.netContracts > 0 ? "+" : "−"}
              {formatters.amount.format(Math.abs(line.netContracts))}
            </dd>
          </div>
          <div>
            <dt>{t("client.portfolio.mark")}</dt>
            <dd>
              {line.mark === null ? (
                <span className="portfolio-waiting">{line.isExpired ? "—" : t("client.portfolio.waiting")}</span>
              ) : (
                <>
                  {formatters.price.format(line.mark)}
                  {line.markSource === "theoretical" && (
                    <span className="portfolio-mark-source"> {t("client.portfolio.theoretical")}</span>
                  )}
                </>
              )}
            </dd>
          </div>
          <div>
            <dt>{t("client.portfolio.markValue")}</dt>
            <dd>{price(line.value)}</dd>
          </div>
          <div>
            <dt>{t("client.portfolio.delta")}</dt>
            <dd>{line.delta === null ? "—" : formatters.greek.format(line.delta)}</dd>
          </div>
        </dl>
        {(onClose || onRoll) && (
          <div className="position-card-actions">
            {onClose && (
              <Button size="sm" variant="outline" onClick={onClose}>
                {t("client.portfolio.close")}
              </Button>
            )}
            {onRoll && (
              <Button size="sm" variant="outline" onClick={onRoll}>
                {t("client.portfolio.roll")}
              </Button>
            )}
          </div>
        )}
      </article>
    </li>
  );
}
