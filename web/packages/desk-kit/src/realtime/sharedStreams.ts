export type StreamKey = string;

export function streamKeyOf(hub: string, method: string, args: readonly unknown[]): StreamKey {
  return JSON.stringify([hub, method, args]);
}

type Watcher<Tab> = { tab: Tab; subscription: string };

export class SharedStreams<Tab> {
  private readonly watchers = new Map<StreamKey, Watcher<Tab>[]>();

  watch(key: StreamKey, tab: Tab, subscription: string): { opensTheStream: boolean } {
    const current = this.watchers.get(key) ?? [];
    this.watchers.set(key, [...current, { tab, subscription }]);
    return { opensTheStream: current.length === 0 };
  }

  watchersOf(key: StreamKey): readonly Watcher<Tab>[] {
    return this.watchers.get(key) ?? [];
  }

  keyOf(tab: Tab, subscription: string): StreamKey | undefined {
    for (const [key, watchers] of this.watchers) {
      if (watchers.some((watcher) => watcher.tab === tab && watcher.subscription === subscription)) {
        return key;
      }
    }
    return undefined;
  }

  stopWatching(tab: Tab, subscription: string): { closesTheStream: StreamKey | undefined } {
    const key = this.keyOf(tab, subscription);
    if (key === undefined) {
      return { closesTheStream: undefined };
    }
    const remaining = this.watchersOf(key).filter(
      (watcher) => watcher.tab !== tab || watcher.subscription !== subscription,
    );
    return this.leave(key, remaining);
  }

  leaveEverything(tab: Tab): StreamKey[] {
    const closed: StreamKey[] = [];
    for (const key of [...this.watchers.keys()]) {
      const remaining = this.watchersOf(key).filter((watcher) => watcher.tab !== tab);
      const { closesTheStream } = this.leave(key, remaining);
      if (closesTheStream !== undefined) {
        closed.push(closesTheStream);
      }
    }
    return closed;
  }

  end(key: StreamKey): readonly Watcher<Tab>[] {
    const watchers = this.watchersOf(key);
    this.watchers.delete(key);
    return watchers;
  }

  private leave(key: StreamKey, remaining: Watcher<Tab>[]): { closesTheStream: StreamKey | undefined } {
    if (remaining.length === 0) {
      this.watchers.delete(key);
      return { closesTheStream: key };
    }
    this.watchers.set(key, remaining);
    return { closesTheStream: undefined };
  }
}
