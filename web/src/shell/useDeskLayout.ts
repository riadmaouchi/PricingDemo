import { useCallback, useEffect, useState } from "react";
import { type DeskLayout, type DeskLayoutStore, defaultDeskLayout, gatewayDeskLayoutStore } from "./deskLayout";

export function useDeskLayout(isEnabled: boolean, store: DeskLayoutStore = gatewayDeskLayoutStore) {
  const [layout, setLayout] = useState<DeskLayout>(defaultDeskLayout);
  useEffect(() => {
    if (!isEnabled) {
      return;
    }
    let isCurrent = true;
    store
      .read()
      .then((read) => {
        if (isCurrent) {
          setLayout(read);
        }
      })
      .catch(() => {});
    return () => {
      isCurrent = false;
    };
  }, [isEnabled, store]);
  const change = useCallback(
    (next: DeskLayout) => {
      setLayout(next);
      store.save(next).catch(() => {});
    },
    [store],
  );
  return { layout, change };
}
