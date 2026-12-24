import { decodeMulti, encode } from "@msgpack/msgpack";
import type { Plugin } from "vite";
import { type RawData, type WebSocket, WebSocketServer } from "ws";

const simulatedHubPath = "/hubs/option-chains";
const endOfHandshake = 0x1e;
const invocation = 1;
const streamItem = 2;
const completion = 3;
const streamInvocation = 4;
const completedWithoutResult = 2;
const completedWithResult = 3;

function framed(message: unknown): Buffer {
  const body = encode(message);
  const length: number[] = [];
  let remaining = body.length;
  do {
    length.push((remaining & 0x7f) | (remaining > 0x7f ? 0x80 : 0));
    remaining >>= 7;
  } while (remaining > 0);
  return Buffer.concat([Buffer.from(length), body]);
}

function messagesIn(data: Buffer): unknown[][] {
  const messages: unknown[][] = [];
  let offset = 0;
  while (offset < data.length) {
    let length = 0;
    let shift = 0;
    let byte: number;
    do {
      byte = data.readUInt8(offset++);
      length |= (byte & 0x7f) << shift;
      shift += 7;
    } while (byte & 0x80);
    messages.push([...decodeMulti(data.subarray(offset, offset + length))][0] as unknown[]);
    offset += length;
  }
  return messages;
}

function answer(socket: WebSocket, [kind, , id, method, args]: unknown[]): void {
  if (kind === streamInvocation) {
    for (const value of args as unknown[]) {
      socket.send(framed([streamItem, {}, id, value]));
    }
    socket.send(framed([completion, {}, id, completedWithoutResult]));
  } else if (kind === invocation) {
    socket.send(framed([completion, {}, id, completedWithResult, method]));
  }
}

function serve(socket: WebSocket): void {
  let isGreeted = false;
  socket.on("message", (raw: RawData) => {
    let data = Buffer.from(raw as Buffer);
    if (!isGreeted) {
      isGreeted = true;
      socket.send(Buffer.from([0x7b, 0x7d, endOfHandshake]));
      data = data.subarray(data.indexOf(endOfHandshake) + 1);
    }
    for (const message of messagesIn(data)) {
      answer(socket, message);
    }
  });
}

export const simulatedDeskHub: Plugin = {
  name: "simulated-desk-hub",
  configureServer(server) {
    const hub = new WebSocketServer({ noServer: true });
    hub.on("connection", serve);
    server.httpServer?.on("upgrade", (request, socket, head) => {
      if (request.url?.startsWith(simulatedHubPath)) {
        hub.handleUpgrade(request, socket, head, (accepted) => hub.emit("connection", accepted, request));
      }
    });
  },
};
