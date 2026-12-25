import { existsSync, readdirSync, readFileSync } from "node:fs";
import type { PipelineFiles } from "./pipelineChecks.ts";

export function pipelineFilesUnder(repositoryRoot: URL): PipelineFiles {
  return new Map(
    ["ci/src/", "ci/cli/"]
      .filter((directory) => existsSync(new URL(directory, repositoryRoot)))
      .flatMap((directory) =>
        readdirSync(new URL(directory, repositoryRoot), { recursive: true, encoding: "utf8" })
          .filter((file) => file.endsWith(".ts"))
          .map((file) => [`${directory}${file}`, readFileSync(new URL(`${directory}${file}`, repositoryRoot), "utf8")] as const),
      ),
  );
}
