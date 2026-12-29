import { useDeskQuoteRequests } from "@pricing/desk-kit/quotes/deskQuoteRequests";
import { useEffect, useState } from "react";
import { clientTiersOf } from "./clientCard";

const clientTiersRefreshInMilliseconds = 30_000;

export function useClientTiers(): ReadonlyMap<string, string> {
  const client = useDeskQuoteRequests();
  const [tiers, setTiers] = useState<ReadonlyMap<string, string>>(new Map());
  useEffect(() => {
    let isCurrent = true;
    const read = () =>
      client
        .describeAutoPricingRules()
        .then((rules) => {
          if (isCurrent) {
            setTiers(clientTiersOf(rules.ClientTiers));
          }
        })
        .catch(() => {});
    void read();
    const timer = window.setInterval(() => void read(), clientTiersRefreshInMilliseconds);
    return () => {
      isCurrent = false;
      window.clearInterval(timer);
    };
  }, [client]);
  return tiers;
}
