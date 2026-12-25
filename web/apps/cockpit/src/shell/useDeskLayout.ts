import {
  deskPreferenceChannel,
  type PreferenceChannel,
  usePreferenceFromOtherTabs,
} from "@pricing/desk-kit/realtime/preferenceChannel";
import { useCallback, useEffect, useRef, useState } from "react";
import {
  type DeskLayout,
  type DeskLayoutStore,
  defaultDeskLayout,
  deskLayoutOf,
  gatewayDeskLayoutStore,
} from "./deskLayout";

export const deskLayoutPreference = "desk-layout";

export function useDeskLayout(
  isEnabled: boolean,
  store: DeskLayoutStore = gatewayDeskLayoutStore,
  channel: PreferenceChannel = deskPreferenceChannel,
) {
  const [layout, setLayout] = useState<DeskLayout>(defaultDeskLayout);
  const isChangedByTheTrader = useRef(false);
  useEffect(() => {
    if (!isEnabled) {
      return;
    }
    let isCurrent = true;
    store
      .read()
      .then((read) => {
        if (isCurrent && !isChangedByTheTrader.current) {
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
      isChangedByTheTrader.current = true;
      setLayout(next);
      store.save(next).catch(() => {});
      channel.announce(deskLayoutPreference, next);
    },
    [store, channel],
  );
  usePreferenceFromOtherTabs(deskLayoutPreference, deskLayoutOf, setLayout, channel);
  return { layout, change };
}
