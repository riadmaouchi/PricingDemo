import { execFileSync } from "node:child_process";
import { existsSync, mkdirSync, readdirSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { basename, join, resolve } from "node:path";
import { releaseListArguments, templateArguments, withCertificatesIssuedByCertManager } from "./deploymentRender.ts";
import { confinedPath } from "./workspacePaths.ts";

const repositoryRoot = resolve(import.meta.dirname, "..");
const choiceOf = (name: string) => (existsSync(join(repositoryRoot, ".local", name)) ? readFileSync(join(repositoryRoot, ".local", name), "utf8").trim() : "");

export function renderDeployment(environment: string, outputDirectory = join(repositoryRoot, ".local", "rendered", environment)): string {
  rmSync(outputDirectory, { recursive: true, force: true });
  mkdirSync(outputDirectory, { recursive: true });
  const choices = {
    environment,
    imageTag: process.env.PRICING_IMAGE_TAG,
    imageTagsFile: process.env.PRICING_IMAGE_TAGS_FILE,
    monitoringOn: choiceOf("monitoring") === "on",
    profilingOn: choiceOf("profiling") === "on",
  };
  const deploy = join(repositoryRoot, "deploy");
  writeFileSync(join(outputDirectory, "releases.json"), execFileSync("helmfile", releaseListArguments(choices), { cwd: deploy, stdio: ["ignore", "pipe", "inherit"] }));
  execFileSync("helmfile", templateArguments(choices, outputDirectory), { cwd: deploy, stdio: ["ignore", "ignore", "inherit"] });
  for (const path of readdirSync(outputDirectory, { recursive: true, encoding: "utf8" })) {
    const file = join(outputDirectory, path);
    if (basename(path).startsWith("._")) {
      rmSync(file, { force: true });
    } else if (path.startsWith("chaos-mesh/") && path.endsWith(".yaml")) {
      writeFileSync(file, withCertificatesIssuedByCertManager(readFileSync(file, "utf8")));
    }
  }
  return outputDirectory;
}

if (import.meta.main) {
  const [environment, outputDirectory] = process.argv.slice(2);
  if (!environment) {
    throw new Error("usage: renderDeploymentCommand.ts <environment> [output directory]");
  }
  console.log(renderDeployment(environment, outputDirectory ? confinedPath(outputDirectory) : undefined));
}
