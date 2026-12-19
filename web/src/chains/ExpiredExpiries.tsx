import { useTranslation } from "react-i18next";
import { Popover, PopoverContent, PopoverTrigger } from "@/components/ui/popover";
import { useDeskFormatters } from "../i18n/deskLanguage";
import { ExpiredExpiriesTrigger } from "./ExpiredExpiriesTrigger";
import { describeExpiry } from "./expiryCalendar";

type ExpiredExpiriesProps = {
  expired: readonly string[];
  expiryDate: string;
  isShowingAnExpiredChain: boolean;
  onSelect: (expiryDate: string) => void;
};

export function ExpiredExpiries({
  expired,
  expiryDate,
  isShowingAnExpiredChain,
  onSelect,
}: Readonly<ExpiredExpiriesProps>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  return (
    <Popover>
      <PopoverTrigger asChild>
        <ExpiredExpiriesTrigger
          label={isShowingAnExpiredChain ? describeExpiry(expiryDate, formatters.expiry) : t("expiries.expiredTitle")}
          isActive={isShowingAnExpiredChain}
          count={expired.length}
        />
      </PopoverTrigger>
      <PopoverContent align="start" className="w-52 p-1">
        <ul className="expired-expiries" aria-label={t("expiries.expiredTitle")}>
          {expired.map((expiry) => (
            <li key={expiry}>
              <button
                type="button"
                className="expired-expiry"
                aria-current={expiry === expiryDate}
                onClick={() => onSelect(expiry)}
              >
                <span>{describeExpiry(expiry, formatters.expiry)}</span>
                <span className="expired-expiry-label">{t("expiries.expired")}</span>
              </button>
            </li>
          ))}
        </ul>
      </PopoverContent>
    </Popover>
  );
}
