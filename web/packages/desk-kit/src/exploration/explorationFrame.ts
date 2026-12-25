export type ExploredColumnType = "string" | "integer" | "float" | "date" | "datetime";

export type Exploration = {
  columns: Record<string, ExploredColumnType>;
  rows: Record<string, string | number | null>[];
  groupedBy: string[];
  measures: string[];
};

export type ExplorationRequest = {
  kind: "explore";
  exploration: Exploration;
  isDark: boolean;
  language: "fr" | "en";
};

export type ExplorationAnswer = { kind: "ready" } | { kind: "shown" } | { kind: "failed" };

type PageAddress = Pick<Location, "protocol" | "hostname" | "host">;

const developmentHostname = "localhost";
const developmentDesk = `${developmentHostname}:5173`;
const developmentExploration = `${developmentHostname}:5175`;
const explorationPrefix = "explore.";

export function explorationOriginOf(desk: PageAddress): string {
  const host = desk.hostname === developmentHostname ? developmentExploration : `${explorationPrefix}${desk.host}`;
  return `${desk.protocol}//${host}`;
}

export function deskOriginOf(exploration: PageAddress): string {
  const host =
    exploration.hostname === developmentHostname ? developmentDesk : exploration.host.slice(explorationPrefix.length);
  return `${exploration.protocol}//${host}`;
}
