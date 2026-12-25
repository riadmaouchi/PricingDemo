import { type Container, dag, type Secret, type Service } from "@dagger.io/dagger";
import { ciImageReferencesOf, reuseSummaryOf } from "../ciImages.js";
import { installedWithPodReports, k3sServerWithContainerRuntimeWarnings, referenceDataReconciledOnce, smokeTestsWithPlatformReport } from "../platformInstall.js";
import { k3sRegistries, platformImageReference, platformImageRegistry } from "../platformRegistry.js";
import { deskNodeOnDebianImage, helmfileImage, playwrightImage } from "./checkTools.js";
import { platformImages } from "./imageRecipes.js";
import type { Pipeline } from "./pipeline.js";
import { previouslyBuiltImage } from "./publishedImages.js";

const registryImage = "registry:3.0.0@sha256:6c5666b861f3505b116bb9aa9b25175e71210414bd010d92035ff64018f9457e";
const k3sImage = "rancher/k3s:v1.34.1-k3s1@sha256:5e0707cfd1239b358ef73f3254bc3eadc027dd30cd5ec6ca41e29e47652a1b8c";
const craneImage = "gcr.io/go-containerregistry/crane:v0.22.1@sha256:1f968817b95790bed063f71175aa6b8ff879fa17064020415f3e18bb6e6a36e1";
const simulatedPlatformImageTag = "local";
const simulatedPlatformHost = "pricing.localtest.me";

export async function helmInstallTest(pipeline: Pipeline): Promise<string> {
  return (await installedPlatform(pipeline, "pricing-install-test")).installed.stdout();
}

export async function simulatedPlatformEndToEndTests(pipeline: Pipeline, ciImages = "", ciImagesUsername = "", ciImagesToken?: Secret): Promise<string> {
  const { installed, images } = await installedPlatform(pipeline, "pricing-simulated-platform", ciImages, ciImagesUsername, ciImagesToken);
  const kubectl = installed.file("/usr/local/bin/kubectl");
  const kubeconfig = installed.file("/root/.kube/config");
  const deskNode = dag.container().from(deskNodeOnDebianImage);
  const tested = await dag
    .container()
    .from(playwrightImage)
    .withDirectory("/usr/local/lib/node_modules/npm", deskNode.directory("/usr/local/lib/node_modules/npm"))
    .withFile("/usr/local/bin/node", deskNode.file("/usr/local/bin/node"))
    .withExec(["ln", "-sf", "/usr/local/lib/node_modules/npm/bin/npm-cli.js", "/usr/local/bin/npm"])
    .withExec(["ln", "-sf", "/usr/local/lib/node_modules/npm/bin/npx-cli.js", "/usr/local/bin/npx"])
    .withFile("/usr/local/bin/kubectl", kubectl, { permissions: 0o755 })
    .withFile("/root/.kube/config", kubeconfig)
    .withEnvVariable("KUBECONFIG", "/root/.kube/config")
    .withMountedCache("/root/.npm", dag.cacheVolume("npm-cache"))
    .withDirectory("/web", pipeline.source.directory("web"), { exclude: ["node_modules", "dist"] })
    .withWorkdir("/web")
    .withExec(["npm", "ci", "--ignore-scripts", "--engine-strict"])
    .withEnvVariable("DESK_URL", `https://${simulatedPlatformHost}`)
    .withEnvVariable("CLIENT_SITE_URL", `https://client.${simulatedPlatformHost}`)
    .withEnvVariable("CI", "true")
    .withExec([
      "sh",
      "-c",
      [
        "set -e",
        "edge=$(kubectl -n envoy-gateway-system get service -l gateway.envoyproxy.io/owning-gateway-name -o jsonpath='{.items[0].metadata.name}')",
        "kubectl -n envoy-gateway-system port-forward service/$edge 443:443 >/tmp/edge.log 2>&1 &",
        "attempts=0",
        "until node -e \"require('net').connect(443, '127.0.0.1').on('connect', () => process.exit(0)).on('error', () => process.exit(1))\"; do attempts=$((attempts + 1)); if [ $attempts -ge 90 ]; then cat /tmp/edge.log; exit 1; fi; sleep 1; done",
        smokeTestsWithPlatformReport(
          "npx playwright test --project chromium --grep @calibration --retries 0 --reporter list && npx playwright test --project chromium --grep @smoke --repeat-each 2 --retries 0 --reporter list",
        ),
      ].join("\n"),
    ])
    .stdout();
  return `${images}\n${tested}`;
}

export async function installedPlatform(pipeline: Pipeline, clusterName: string, ciImages = "", ciImagesUsername = "", ciImagesToken?: Secret): Promise<{ installed: Container; images: string }> {
  const registry = await dag.container().from(registryImage).withExposedPort(5000).asService({ useEntrypoint: true }).start();
  const images = await pushedPlatformImages(pipeline, registry, ciImages, ciImagesUsername, ciImagesToken);
  const registries = dag.directory().withNewFile("registries.yaml", k3sRegistries()).file("registries.yaml");
  const k3s = dag.k3S(clusterName, { image: k3sImage });
  const serverContainer = k3s.container().withServiceBinding("registry", registry).withMountedFile("/etc/rancher/k3s/registries.yaml", registries);
  const cluster = k3s.withContainer(serverContainer);
  await serverContainer.asService({ args: ["sh", "-c", k3sServerWithContainerRuntimeWarnings()], insecureRootCapabilities: true, useEntrypoint: true }).start();
  const installed = await dag
    .container()
    .from(helmfileImage)
    .withFile("/root/.kube/config", cluster.config())
    .withEnvVariable("KUBECONFIG", "/root/.kube/config")
    .withDirectory("/deploy", pipeline.source.directory("deploy"))
    .withWorkdir("/deploy")
    .withExec([
      "sh",
      "-c",
      installedWithPodReports([
        "helmfile",
        "--environment",
        "local",
        "--state-values-set",
        `imageRegistry=${platformImageRegistry}`,
        "--state-values-set",
        "imagePullPolicy=IfNotPresent",
        "--state-values-set",
        "logsAndTraces=false",
        "--state-values-set",
        "chaosExperiments=false",
        "--state-values-set",
        "traderAbsenceTimeout=00:00:00",
        "--state-values-set",
        "simulatedMarket=true",
        "apply",
        "--skip-diff-on-install",
      ]),
    ])
    .withExec(["sh", "-c", referenceDataReconciledOnce()])
    .withExec(["helm", "test", "pricing-platform", "--namespace", "pricing", "--timeout", "5m", "--logs"])
    .sync();
  return { installed, images };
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
