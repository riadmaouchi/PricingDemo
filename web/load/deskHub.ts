import type { CookieJar } from "k6/http";
import { clearInterval, setInterval } from "k6/timers";
import { WebSocket } from "k6/websockets";
import { framed, messagesOf, type PackedValue, pack, unpack } from "./messagePack.ts";

const recordSeparator = "\u001e";
const invocation = 1;
const streamItem = 2;
const completion = 3;
const streamInvocation = 4;
const ping = 6;
const close = 7;
const errorResult = 1;
const keepAliveMilliseconds = 15_000;
const openState = 1;
const valuesNotRead = new Set(["Measures", "ChangedOptionIndices", "MeasureNames", "VenueNames"]);

type Pending = {
  onItem: (item: PackedValue, byteCount: number) => void;
  onCompletion: (error: string | null, result: PackedValue) => void;
};

export type HubFailureListener = (failure: string) => void;

export class DeskHub {
  private readonly socket: WebSocket;
  private readonly pending = new Map<string, Pending>();
  private readonly keepAlive: ReturnType<typeof setInterval>;
  private nextInvocationId = 1;
  private isHandshaken = false;
  private isClosing = false;
  private queued: Array<() => void> = [];
  private readonly onFailure: HubFailureListener;

  constructor(url: string, jar: CookieJar, origin: string, onFailure: HubFailureListener) {
    this.onFailure = onFailure;
    this.socket = new WebSocket(url.replace(/^http/, "ws"), null, { jar, headers: { Origin: origin } });
    this.socket.binaryType = "arraybuffer";
    this.socket.onopen = () =>
      this.socket.send(`${JSON.stringify({ protocol: "messagepack", version: 1 })}${recordSeparator}`);
    this.socket.onmessage = (event) => this.receive(event?.data, onFailure);
    this.socket.onerror = (event) =>
      onFailure(`hub ${url}: ${String((event as { error?: unknown } | undefined)?.error ?? "socket error")}`);
    this.socket.onclose = () => {
      if (!this.isClosing) {
        onFailure(`hub ${url} closed by the gateway`);
      }
      this.stopKeepAlive();
    };
    this.keepAlive = setInterval(() => this.sendWhenReady([ping]), keepAliveMilliseconds);
  }

  stream(
    target: string,
    args: PackedValue[],
    onItem: (item: PackedValue, byteCount: number) => void,
    onEnd: (error: string | null) => void,
  ) {
    const invocationId = String(this.nextInvocationId++);
    this.pending.set(invocationId, { onItem, onCompletion: (error) => onEnd(error) });
    this.sendWhenReady([streamInvocation, {}, invocationId, target, args, []]);
  }

  invoke(target: string, args: PackedValue[], onCompletion: (error: string | null, result: PackedValue) => void) {
    const invocationId = String(this.nextInvocationId++);
    this.pending.set(invocationId, { onItem: () => {}, onCompletion });
    this.sendWhenReady([invocation, {}, invocationId, target, args, []]);
  }

  close() {
    this.isClosing = true;
    this.stopKeepAlive();
    this.socket.close();
  }

  private stopKeepAlive() {
    clearInterval(this.keepAlive);
  }

  private sendWhenReady(message: PackedValue) {
    const send = () => {
      if (this.socket.readyState !== openState) {
        if (!this.isClosing) {
          this.onFailure("hub call after the gateway closed the connection");
        }
        return;
      }
      this.socket.send(framed(pack(message)).buffer as ArrayBuffer);
    };
    if (this.isHandshaken) {
      send();
    } else {
      this.queued.push(send);
    }
  }

  private receive(data: unknown, onFailure: HubFailureListener) {
    let bytes =
      typeof data === "string"
        ? new Uint8Array([...data].map((character) => character.charCodeAt(0)))
        : new Uint8Array(data as ArrayBuffer);
    if (!this.isHandshaken) {
      const end = bytes.indexOf(0x1e);
      const handshake = String.fromCharCode(...bytes.subarray(0, end));
      if (handshake !== "{}") {
        onFailure(`hub handshake refused: ${handshake}`);
        return;
      }
      this.isHandshaken = true;
      for (const send of this.queued) {
        send();
      }
      this.queued = [];
      bytes = bytes.subarray(end + 1);
    }
    for (const message of messagesOf(bytes)) {
      this.dispatch(unpack(message, valuesNotRead) as PackedValue[], message.length, onFailure);
    }
  }

  private dispatch(message: PackedValue[], byteCount: number, onFailure: HubFailureListener) {
    const [type, , invocationId] = message;
    if (type === streamItem) {
      this.pending.get(String(invocationId))?.onItem(message[3] ?? null, byteCount);
    } else if (type === completion) {
      const pending = this.pending.get(String(invocationId));
      this.pending.delete(String(invocationId));
      const resultKind = message[3];
      pending?.onCompletion(resultKind === errorResult ? String(message[4]) : null, message[4] ?? null);
    } else if (type === close) {
      onFailure(`hub closed: ${String(message[1] ?? "without error")}`);
    }
  }
}
