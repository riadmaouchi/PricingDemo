import { type Container, dag, type Directory, type File, ReturnType, type Secret, type Service } from "@dagger.io/dagger";
import { ciImageReferencesOf, reuseSummaryOf } from "../ciImages.js";
import { backupStoreInstalled, backupStoreManifest, platformValuesWithBackups, restoredDatabasesManifest, restoredDatabasesRendered, restoreWithDatabaseReport } from "../databaseBackupStore.js";
import { containerRuntimeLog, helmfileApply, installedWithPodReports, k3sServerCommand, k3sServerWithContainerRuntimeWarnings, recordingsOfTheScenarios, referenceDataReconciledOnce, releasesThatNeedNoPlatformImage, releaseThatRunsThePlatformImages, smokeTests, smokeTestsWithPlatformReport, throughTheEdge } from "../platformInstall.js";
import { answersOfTheApis } from "../measuredFigures.js";
import { k3sRegistries, platformImageReference, platformImageRegistry } from "../platformRegistry.js";
import { everyMeasureIsStillRead, nodeWhoseMountsReachItsAgents, onlyTheMeshEnters, platformValuesInTheMesh } from "../serviceMesh.js";
import { deskNodeOnDebianImage, helmfileImage, playwrightImage } from "./checkTools.js";
import { keepFigures, keptReports } from "./keptReports.js";
import { platformImages } from "./imageRecipes.js";
import type { Pipeline } from "./pipeline.js";
import { previouslyBuiltImage } from "./publishedImages.js";

const ffmpegImage = "linuxserver/ffmpeg:version-9.1-cli@sha256:03edd818f750c2b144872eac9de11396efec9502fecebe4ad3491c84382dd07d";
const registryImage = "registry:3.0.0@sha256:6c5666b861f3505b116bb9aa9b25175e71210414bd010d92035ff64018f9457e";
const k3sImage = "rancher/k3s:v1.34.1-k3s1@sha256:5e0707cfd1239b358ef73f3254bc3eadc027dd30cd5ec6ca41e29e47652a1b8c";
const craneImage = "gcr.io/go-containerregistry/crane:v0.22.1@sha256:1f968817b95790bed063f71175aa6b8ff879fa17064020415f3e18bb6e6a36e1";
const simulatedPlatformImageTag = "local";
const simulatedPlatformHost = "pricing.localtest.me";
const uvImage = "ghcr.io/astral-sh/uv:0.13.17@sha256:8378047194bd6f361220fb1a9af9cebb3f348ae967f2c7d5997d47fc3dd64fe9";
const schemathesisVersion = "4.36.5";
const schemathesisDependenciesUntil = "2026-12-28T00:00:00Z";
const calibratedByATrader = "npx playwright test --project chromium --grep @calibration --retries 0 --reporter list";
const screensCaptured = "npx playwright test --config playwright.screens.config.ts";

export async function helmInstallTest(pipeline: Pipeline): Promise<string> {
  return (await installedPlatform(pipeline, "pricing-install-test")).installed.stdout();
}

export async function simulatedPlatformEndToEndTests(pipeline: Pipeline, ciImages = "", ciImagesUsername = "", ciImagesToken?: Secret, smokeTestPasses = 2, scenarios: string | null = null): Promise<string> {
  const [{ installed, images }, browser] = await Promise.all([
    installedPlatform(pipeline, "pricing-simulated-platform", ciImages, ciImagesUsername, ciImagesToken),
    withTheApiDocuments(pipeline, traderBrowser(pipeline)).sync(),
  ]);
  const tested = await signedIntoTheClusterOf(installed, browser)
    .withExec(["sh", "-c", throughTheEdge(smokeTestsWithPlatformReport([calibratedByATrader, smokeTests(smokeTestPasses), ...(scenarios ? [scenarios] : [])].join(" && ")))], { expect: ReturnType.Any })
    .sync();
  const told = await tested.stdout();
  keepFigures(answersOfTheApis(told));
  if ((await tested.exitCode()) !== 0) {
    keptReports.others.push({ name: recordingsOfTheScenarios, directory: tested.directory(`/web/${recordingsOfTheScenarios}`) });
    throw new Error(`${told}\n${await tested.stderr()}`);
  }
  return `${images}\n${told}`;
}

export async function screensOfTheProjectSite(pipeline: Pipeline, ciImages = "", ciImagesUsername = "", ciImagesToken?: Secret): Promise<Directory> {
  const [{ installed }, browser] = await Promise.all([
    installedPlatform(pipeline, "pricing-screens", ciImages, ciImagesUsername, ciImagesToken),
    traderBrowser(pipeline).sync(),
  ]);
  const captured = await signedIntoTheClusterOf(installed, browser)
    .withExec(["mkdir", "-p", "/site/src/assets/screens", "/site/src/assets/films"])
    .withExec(["sh", "-c", throughTheEdge(smokeTestsWithPlatformReport(`${calibratedByATrader} && ${screensCaptured}`))], { expect: ReturnType.Any })
    .sync();
  const passed = (await captured.exitCode()) === 0;
  return dag
    .directory()
    .withNewFile("verdict", passed ? "passed" : "failed")
    .withNewFile("report.txt", `${await captured.stdout()}\n${await captured.stderr()}`)
    .withDirectory("screens", captured.directory("/site/src/assets/screens"))
    .withDirectory("films", animatedPictures(captured.directory("/site/src/assets/films")));
}

function animatedPictures(films: Directory): Directory {
  return dag
    .container()
    .from(ffmpegImage)
    .withDirectory("/films", films)
    .withWorkdir("/films")
    .withExec(["sh", "-c", 'set -e; mkdir /animated; for film in *.webm; do [ -e "$film" ] || continue; ffmpeg -loglevel error -i "$film" -vf fps=8,scale=1000:-2 -loop 0 -quality 80 "/animated/${film%.webm}.webp"; done'])
    .directory("/animated");
}

export async function recoveryAndRestoreTests(pipeline: Pipeline, ciImages = "", ciImagesUsername = "", ciImagesToken?: Secret): Promise<string> {
  const [{ installed, images }, browser] = await Promise.all([
    installedPlatform(pipeline, "pricing-recovery", ciImages, ciImagesUsername, ciImagesToken, { backsUpDatabases: true }),
    traderBrowser(pipeline).sync(),
  ]);
  const recovered = await signedIntoTheClusterOf(installed, browser)
    .withDirectory("/eng", pipeline.source.directory("eng"), { exclude: ["node_modules"] })
    .withExec(["sh", "-c", throughTheEdge(smokeTestsWithPlatformReport(`${calibratedByATrader} && KUBE_CONTEXT=$(kubectl config current-context) node /eng/podRecoveryCommand.ts`))])
    .sync();
  const restored = recovered
    .withFile(restoredDatabasesManifest, installed.file(restoredDatabasesManifest))
    .withEnvVariable("RESTORED_DATABASES_MANIFEST", restoredDatabasesManifest)
    .withExec(["sh", "-c", restoreWithDatabaseReport("KUBE_CONTEXT=$(kubectl config current-context) node /eng/databaseRestoreCommand.ts")]);
  return [images, await recovered.stdout(), await restored.stdout()].join("\n");
}

export async function strictMeshTests(pipeline: Pipeline, ciImages = "", ciImagesUsername = "", ciImagesToken?: Secret): Promise<string> {
  const [{ installed, images }, browser] = await Promise.all([
    installedPlatform(pipeline, "pricing-mesh", ciImages, ciImagesUsername, ciImagesToken, { inTheMesh: true }),
    traderBrowser(pipeline).sync(),
  ]);
  const enclosed = await installed
    .withExec(["sh", "-c", onlyTheMeshEnters()])
    .withExec(["sh", "-c", everyMeasureIsStillRead()])
    .sync();
  const traded = signedIntoTheClusterOf(enclosed, browser).withExec(["sh", "-c", throughTheEdge(smokeTestsWithPlatformReport(`${calibratedByATrader} && ${smokeTests(1)}`))]);
  return [images, await enclosed.stdout(), await traded.stdout()].join("\n");
}

interface Installation {
  backsUpDatabases?: boolean;
  inTheMesh?: boolean;
}

function signedIntoTheClusterOf(installed: Container, browser: Container): Container {
  return browser
    .withFile("/usr/local/bin/kubectl", installed.file("/usr/local/bin/kubectl"), { permissions: 0o755 })
    .withFile("/root/.kube/config", installed.file("/root/.kube/config"))
    .withEnvVariable("KUBECONFIG", "/root/.kube/config");
}

function withTheApiDocuments(pipeline: Pipeline, browser: Container): Container {
  return browser
    .withFile("/usr/local/bin/uv", dag.container().from(uvImage).file("/uv"))
    .withEnvVariable("UV_TOOL_BIN_DIR", "/usr/local/bin")
    .withExec(["uv", "tool", "install", "--python", "3.13", "--exclude-newer", schemathesisDependenciesUntil, `schemathesis==${schemathesisVersion}`])
    .withDirectory("/workspace/eng", pipeline.source.directory("eng"), { exclude: ["node_modules"] })
    .withDirectory("/workspace/api", pipeline.source.directory("api"));
}

function traderBrowser(pipeline: Pipeline): Container {
  const deskNode = dag.container().from(deskNodeOnDebianImage);
  return dag
    .container()
    .from(playwrightImage)
    .withDirectory("/usr/local/lib/node_modules/npm", deskNode.directory("/usr/local/lib/node_modules/npm"))
    .withFile("/usr/local/bin/node", deskNode.file("/usr/local/bin/node"))
    .withExec(["ln", "-sf", "/usr/local/lib/node_modules/npm/bin/npm-cli.js", "/usr/local/bin/npm"])
    .withExec(["ln", "-sf", "/usr/local/lib/node_modules/npm/bin/npx-cli.js", "/usr/local/bin/npx"])
    .withMountedCache("/root/.npm", dag.cacheVolume("npm-cache"))
    .withDirectory("/web", pipeline.source.directory("web"), { exclude: ["node_modules", "dist"] })
    .withWorkdir("/web")
    .withExec(["npm", "ci", "--ignore-scripts", "--engine-strict"])
    .withEnvVariable("DESK_URL", `https://${simulatedPlatformHost}`)
    .withEnvVariable("CLIENT_SITE_URL", `https://client.${simulatedPlatformHost}`)
    .withEnvVariable("CI", "true");
}

export async function installedPlatform(pipeline: Pipeline, clusterName: string, ciImages = "", ciImagesUsername = "", ciImagesToken?: Secret, { backsUpDatabases = false, inTheMesh = false }: Installation = {}): Promise<{ installed: Container; images: string }> {
  const moreValues = [...(backsUpDatabases ? platformValuesWithBackups : []), ...(inTheMesh ? platformValuesInTheMesh : [])];
  const server = inTheMesh ? k3sServerWithContainerRuntimeWarnings(containerRuntimeLog, nodeWhoseMountsReachItsAgents(`exec ${k3sServerCommand}`)) : k3sServerWithContainerRuntimeWarnings();
  const registry = await dag.container().from(registryImage).withExposedPort(5000).asService({ useEntrypoint: true }).start();
  const registries = dag.directory().withNewFile("registries.yaml", k3sRegistries()).file("registries.yaml");
  const k3s = dag.k3S(clusterName, { image: k3sImage });
  const serverContainer = k3s.container().withServiceBinding("registry", registry).withMountedFile("/etc/rancher/k3s/registries.yaml", registries);
  const cluster = k3s.withContainer(serverContainer);
  const [images, infrastructure] = await Promise.all([
    pushedPlatformImages(pipeline, registry, ciImages, ciImagesUsername, ciImagesToken),
    installedInfrastructure(pipeline, cluster.config(), serverContainer.asService({ args: ["sh", "-c", server], insecureRootCapabilities: true, useEntrypoint: true }), moreValues),
  ]);
  const installed = await (backsUpDatabases ? withBackupStore(infrastructure) : infrastructure)
    .withExec(["sh", "-c", installedWithPodReports(helmfileApply(releaseThatRunsThePlatformImages, platformImageRegistry, moreValues))])
    .withExec(["sh", "-c", referenceDataReconciledOnce()])
    .withExec(["helm", "test", "pricing-platform", "--namespace", "pricing", "--timeout", "5m", "--logs"])
    .sync();
  return { installed, images };
}

function withBackupStore(infrastructure: Container): Container {
  const manifest = "/backup-store.json";
  return infrastructure
    .withNewFile(manifest, backupStoreManifest())
    .withExec(["sh", "-c", backupStoreInstalled(manifest)])
    .withExec(["sh", "-c", restoredDatabasesRendered(platformImageRegistry, simulatedPlatformImageTag)]);
}

async function installedInfrastructure(pipeline: Pipeline, kubeconfig: File, server: Service, moreValues: readonly string[]): Promise<Container> {
  await server.start();
  return dag
    .container()
    .from(helmfileImage)
    .withFile("/root/.kube/config", kubeconfig)
    .withEnvVariable("KUBECONFIG", "/root/.kube/config")
    .withDirectory("/deploy", pipeline.source.directory("deploy"))
    .withWorkdir("/deploy")
    .withExec(["sh", "-c", installedWithPodReports(helmfileApply(releasesThatNeedNoPlatformImage, platformImageRegistry, moreValues))])
    .sync();
}

export async function pushedPlatformImages(pipeline: Pipeline, registry: Service, ciImages = "", ciImagesUsername = "", ciImagesToken?: Secret): Promise<string> {
  const references = ciImageReferencesOf(ciImages);
  const reused: string[] = [];
  const built: string[] = [];
  await Promise.all(
    platformImages(pipeline).map(async ({ image, name }) => {
      const previous = await previouslyBuiltImage(references.get(name), ciImagesUsername, ciImagesToken);
      (previous ? reused : built).push(name);
      await dag
        .container()
        .from(craneImage)
        .withServiceBinding("registry", registry)
        .withFile(`/images/${name}.tar`, (previous ?? image).asTarball(), { permissions: 0o644 })
        .withExec(["crane", "push", `/images/${name}.tar`, platformImageReference(name, simulatedPlatformImageTag), "--insecure"])
        .sync();
    }),
  );
  return reuseSummaryOf(reused, built);
}
