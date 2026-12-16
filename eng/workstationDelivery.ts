import type { ImageFingerprint } from "./imageFingerprints.ts";

export const runtimeIdentifierOf = (machine: string) => `linux-${machine === "arm64" || machine === "aarch64" ? "arm64" : "x64"}`;

export function imageTagsYaml(fingerprints: readonly ImageFingerprint[]): string {
  const tagLines = fingerprints.map(({ valuesKey, tag }) => ["  ", valuesKey, ": ", tag, "\n"].join("")).join("");
  return `imageTags:\n${tagLines}`;
}

export function imagesToBuild(fingerprints: readonly ImageFingerprint[], alreadyBuilt: (repository: string, tag: string) => boolean, profilingOn: boolean): ImageFingerprint[] {
  return fingerprints.filter((image) => (image.repository !== "dotnet-profiler" || profilingOn) && !alreadyBuilt(image.repository, image.tag));
}

export function servicesDeclaredOnTheBuiltTags(declaredImages: readonly string[], fingerprints: readonly ImageFingerprint[]): boolean {
  const expected = new Set(fingerprints.map(({ repository, tag }) => `pricing/${repository}:${tag}`));
  const platformImages = declaredImages.filter((image) => image.includes("/pricing/")).map((image) => `pricing/${image.slice(image.indexOf("/pricing/") + "/pricing/".length)}`);
  return platformImages.length > 0 && platformImages.every((image) => expected.has(image));
}

export interface ApplicationState {
  name: string;
  syncStatus: string;
  revision: string;
  operationPhase: string;
}

export const everyApplicationSyncedOn = (applications: readonly ApplicationState[], revision: string) =>
  applications.every((application) => application.revision === revision && application.syncStatus === "Synced");

export const applicationsToSynchronise = (applications: readonly ApplicationState[]) =>
  applications.filter((application) => application.syncStatus === "OutOfSync" && application.operationPhase !== "Running").map((application) => application.name);

export const applicationsWithFailedSynchronisation = (applications: readonly ApplicationState[]) =>
  applications.filter((application) => application.operationPhase === "Failed" || application.operationPhase === "Error").map((application) => application.name);

export const runningOperations = (applications: readonly ApplicationState[]) => applications.filter((application) => application.operationPhase === "Running").map((application) => application.name);

export const stageTimingLine = (seconds: number, stage: string) => `${String(Math.round(seconds)).padStart(5)}s  ${stage}\n`;

export const isNativeAot = (projectFile: string) => projectFile.includes("<PublishAot>true</PublishAot>");

export const forcedSynchronisation = JSON.stringify({
  operation: {
    initiatedBy: { username: "workstation-delivery" },
    sync: { syncOptions: ["ServerSideApply=true", "SkipDryRunOnMissingResource=true", "CreateNamespace=true"], syncStrategy: { hook: {} } },
  },
});
