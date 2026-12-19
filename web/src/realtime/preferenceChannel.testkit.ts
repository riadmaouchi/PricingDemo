import { type BroadcastPort, type PreferenceChannel, preferenceChannelOver } from "./preferenceChannel";

type Listener = (event: { data: unknown }) => void;

export function twoTabs(): [PreferenceChannel, PreferenceChannel] {
  const listeners: [Set<Listener>, Set<Listener>] = [new Set(), new Set()];
  const portOf = (own: Set<Listener>, other: Set<Listener>): BroadcastPort => ({
    postMessage: (message) => {
      for (const listener of [...other]) {
        listener({ data: message });
      }
    },
    addEventListener: (_type, listener) => own.add(listener),
    removeEventListener: (_type, listener) => own.delete(listener),
  });
  return [
    preferenceChannelOver(portOf(listeners[0], listeners[1])),
    preferenceChannelOver(portOf(listeners[1], listeners[0])),
  ];
}
