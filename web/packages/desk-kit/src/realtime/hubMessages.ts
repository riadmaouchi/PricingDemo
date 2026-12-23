export type TabRequest =
  | { kind: "invoke"; id: string; hub: string; method: string; args: unknown[] }
  | { kind: "stream"; id: string; hub: string; method: string; args: unknown[] }
  | { kind: "connect"; id: string; hub: string }
  | { kind: "cancel"; id: string }
  | { kind: "leave" };

export type ConnectionState = "reconnecting" | "reconnected" | "closed";

export type WorkerMessage =
  | { kind: "ready" }
  | { kind: "result"; id: string; value: unknown }
  | { kind: "failure"; id: string; message: string }
  | { kind: "item"; id: string; value: unknown }
  | { kind: "complete"; id: string }
  | { kind: "connection"; hub: string; state: ConnectionState };
