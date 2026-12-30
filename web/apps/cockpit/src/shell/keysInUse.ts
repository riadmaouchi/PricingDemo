const keysHeld = new WeakSet<Event>();

export function holdKey(event: Event) {
  keysHeld.add(event);
}

export function isKeyHeld(event: Event): boolean {
  return keysHeld.has(event);
}
