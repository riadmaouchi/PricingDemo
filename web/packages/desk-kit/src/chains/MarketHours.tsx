import { lazy, type ReactNode, Suspense } from "react";
import { hasTradingHours } from "./expiryCalendar";

const ClosedMarket = lazy(() => import("./ClosedMarket").then((module) => ({ default: module.ClosedMarket })));

type MarketHoursProps = {
  underlyingSymbol: string;
  now: number;
  className: string;
  children: ReactNode;
};

export function MarketHours({ underlyingSymbol, now, className, children }: Readonly<MarketHoursProps>) {
  if (!hasTradingHours(underlyingSymbol)) {
    return children;
  }
  return (
    <Suspense fallback={children}>
      <ClosedMarket underlyingSymbol={underlyingSymbol} now={now} className={className}>
        {children}
      </ClosedMarket>
    </Suspense>
  );
}
