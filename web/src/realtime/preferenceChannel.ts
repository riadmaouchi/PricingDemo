import { useEffect, useRef } from "react";

type PreferenceMessage = { kind: string; value: unknown };

export type BroadcastPort = {
  postMessage: (message: PreferenceMessage) => void;
  addEventListener: (type: "message", listener: (event: { data: unknown }) => void) => void;
  removeEventListener: (type: "message", listener: (event: { data: unknown }) => void) => void;
};

export type PreferenceChannel = {
  announce: (kind: string, value: unknown) => void;
  listen: (kind: string, onValue: (value: unknown) => void) => () => void;
};

const isPreferenceMessage = (data: unknown): data is PreferenceMessage =>
  typeof data === "object" && data !== null && typeof (data as PreferenceMessage).kind === "string";

export function preferenceChannelOver(port: BroadcastPort | null): PreferenceChannel {
  return {
    announce: (kind, value) => port?.postMessage({ kind, value }),
    listen: (kind, onValue) => {
      if (port === null) {
        return () => {};
      }
      const listener = ({ data }: { data: unknown }) => {
        if (isPreferenceMessage(data) && data.kind === kind) {
          onValue(data.value);
        }
      };
      port.addEventListener("message", listener);
      return () => port.removeEventListener("message", listener);
    },
  };
}

export const deskPreferenceChannel: PreferenceChannel = preferenceChannelOver(
  import.meta.env.MODE === "test" || typeof BroadcastChannel === "undefined"
    ? null
    : (new BroadcastChannel("pricing-desk.preferences") as unknown as BroadcastPort),
);

export function usePreferenceFromOtherTabs<Preference>(
  kind: string,
  read: (value: unknown) => Preference | null,
  apply: (preference: Preference) => void,
  channel: PreferenceChannel = deskPreferenceChannel,
) {
  const latest = useRef({ read, apply });
  latest.current = { read, apply };
  useEffect(
    () =>
      channel.listen(kind, (value) => {
        const preference = latest.current.read(value);
        if (preference !== null) {
          latest.current.apply(preference);
        }
      }),
    [channel, kind],
  );
}
