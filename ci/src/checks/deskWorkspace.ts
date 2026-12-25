import { type Container, dag } from "@dagger.io/dagger";
import { nodeImage } from "./imageVersions.js";
import type { Pipeline } from "./pipeline.js";

export const deskPackagesInstalled = [
  "sh",
  "-c",
  "for attempt in 1 2 3; do npm ci --ignore-scripts --engine-strict && node scripts/check-native-packages.mjs && exit 0; done; exit 1",
];

export function deskBuild(pipeline: Pipeline): Container {
  return webWorkspace(pipeline).withEnvVariable("DESK_RELEASE", pipeline.buildsARelease ? "true" : "false").withExec(["npm", "run", "build"]);
}

export function webWorkspace(pipeline: Pipeline): Container {
  return dag
    .container()
    .from(nodeImage)
    .withMountedCache("/root/.npm", dag.cacheVolume("npm-cache"))
    .withDirectory("/web", pipeline.source.directory("web"), { exclude: ["node_modules", "dist"] })
    .withWorkdir("/web")
    .withExec(deskPackagesInstalled);
}
