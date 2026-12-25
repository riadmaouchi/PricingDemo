import { dag, type Directory, type Secret } from "@dagger.io/dagger";
import { ciImageReferencesOf, registryOfReference } from "../ciImages.js";
import { helmImage, trivyImage } from "./checkTools.js";
import { platformImages } from "./imageRecipes.js";
import { nginxImage, nodeImage } from "./imageVersions.js";
import { vulnerabilityDatabases } from "./images.js";
import type { Pipeline } from "./pipeline.js";
import { previouslyBuiltImage } from "./publishedImages.js";

const syftImage = "anchore/syft:v1.57.2";
const cosignImage = "ghcr.io/sigstore/cosign/cosign:v3.1.6";
function filesOfEachImage(printed: string, kind: string): Directory {
  return Object.entries(JSON.parse(printed) as Record<string, unknown>).reduce(
    (directory, [image, document]) => directory.withNewFile(`${image}.${kind}.json`, `${JSON.stringify(document, null, 2)}\n`),
    dag.directory(),
  );
}

function registryHostOf(registry: string): string {
  return registry.split("/")[0] ?? registry;
}

export async function publishCiImages(pipeline: Pipeline, ciImages: string, username: string, token: Secret): Promise<string> {
  const references = ciImageReferencesOf(ciImages);
  const published = await Promise.all(
    platformImages(pipeline)
      .filter(({ name }) => references.has(name))
      .map(async ({ image, name }) => {
        const reference = references.get(name) ?? "";
        if (await previouslyBuiltImage(reference, username, token)) {
          return `${name}: already published`;
        }
        return `${name}: ${await image.withRegistryAuth(registryOfReference(reference), username, token).publish(reference)}`;
      }),
  );
  return published.join("\n");
}

export async function publishHelmCharts(pipeline: Pipeline, registry: string, username: string, password: Secret, version: string, identityToken: Secret): Promise<string> {
  const chartsRepository = `oci://${registry}/pricing-charts`;
  await dag
    .container()
    .from(helmImage)
    .withSecretVariable("REGISTRY_PASSWORD", password)
    .withDirectory("/charts", pipeline.source.directory("deploy/helm"))
    .withWorkdir("/charts")
    .withExec(["sh", "-c", `printenv REGISTRY_PASSWORD | helm registry login ${registryHostOf(registry)} -u ${username} --password-stdin`])
    .withExec(["helm", "dependency", "build", "pricing-platform"])
    .withExec(["helm", "package", "pricing-platform", "--version", version, "--app-version", version, "--destination", "/packages"])
    .withExec(["helm", "package", "cluster-baseline", "--version", version, "--destination", "/packages"])
    .withExec(["helm", "push", `/packages/pricing-platform-${version}.tgz`, chartsRepository])
    .withExec(["helm", "push", `/packages/cluster-baseline-${version}.tgz`, chartsRepository])
    .sync();
  return dag
    .container()
    .from(cosignImage)
    .withSecretVariable("SIGSTORE_ID_TOKEN", identityToken)
    .withSecretVariable("REGISTRY_PASSWORD", password)
    .withExec(["sh", "-c", `cosign login ${registryHostOf(registry)} -u ${username} -p "$REGISTRY_PASSWORD"`])
    .withExec(["cosign", "sign", "--yes", `${registry}/pricing-charts/pricing-platform:${version}`])
    .withExec(["cosign", "sign", "--yes", `${registry}/pricing-charts/cluster-baseline:${version}`])
    .stdout();
}

export function publish(pipeline: Pipeline, registry: string, username: string, password: Secret, tag: string): Promise<string[]> {
  const images = platformImages(pipeline);
  return Promise.all(
    images.map(({ image, name }) => image.withRegistryAuth(registry, username, password).publish(`${registry}/${name}:${tag}`)),
  );
}

export function softwareBillsOfMaterials(pipeline: Pipeline): Directory {
  const images = platformImages(pipeline);
  let sbomGenerator = dag.container().from(syftImage);
  for (const { image, name } of images) {
    sbomGenerator = sbomGenerator
      .withFile(`/images/${name}.tar`, image.asTarball())
      .withExec(["/syft", "scan", `docker-archive:/images/${name}.tar`, "--output", `cyclonedx-json=/sbom/${name}.cdx.json`]);
  }
  return sbomGenerator.directory("/sbom");
}

export async function provenancePredicates(pipeline: Pipeline, registry: string, tag: string, invocationId = "local"): Promise<Directory> {
  const startedOn = new Date().toISOString();
  const images = platformImages(pipeline);
  const described = await Promise.all(
    images.map(async ({ image, name }) => ({
      name,
      baseImage: name === "web" ? nginxImage : ((await image.label("org.opencontainers.image.base.name")) ?? ""),
      baseDigest: name === "web" ? "" : ((await image.label("org.opencontainers.image.base.digest")) ?? ""),
    })),
  );
  const sourceDigest = await pipeline.source.digest();
  const predicates = await dag
    .container()
    .from(nodeImage)
    .withDirectory("/workspace/eng", pipeline.source.directory("eng"))
    .withWorkdir("/workspace")
    .withExec([
      "node", "eng/slsaProvenanceCommand.ts", JSON.stringify(described),
      "--registry", registry, "--tag", tag, "--source-digest", sourceDigest, "--invocation-id", invocationId,
      "--started-on", startedOn, "--finished-on", new Date().toISOString(),
    ])
    .stdout();
  return filesOfEachImage(predicates, "provenance");
}

export function vulnerabilityReports(pipeline: Pipeline): Directory {
  const databases = vulnerabilityDatabases();
  let reports = dag.directory();
  for (const { image, name } of platformImages(pipeline)) {
    reports = reports.withFile(
      `${name}.json`,
      dag
        .container()
        .from(trivyImage)
        .withDirectory("/trivy", databases)
        .withFile("/image.tar", image.asTarball())
        .withExec([
          "trivy", "image", "--input", "/image.tar", "--cache-dir", "/trivy", "--skip-db-update", "--skip-java-db-update",
          "--format", "json", "--output", "/report.json",
        ])
        .file("/report.json"),
    );
  }
  return reports;
}

export async function vexDocuments(pipeline: Pipeline, references: string[], timestamp: string): Promise<Directory> {
  const referencesByImage = Object.fromEntries(platformImages(pipeline).map(({ name }, index) => [name, references[index] ?? ""]));
  const documents = await dag
    .container()
    .from(nodeImage)
    .withDirectory("/workspace/eng", pipeline.source.directory("eng"))
    .withFile("/workspace/deploy/vex/assessments.json", pipeline.source.file("deploy/vex/assessments.json"))
    .withDirectory("/workspace/vex-reports", vulnerabilityReports(pipeline))
    .withWorkdir("/workspace")
    .withExec(["node", "eng/openVexCommand.ts", JSON.stringify(referencesByImage), "--timestamp", timestamp])
    .stdout();
  return filesOfEachImage(documents, "openvex");
}

export async function publishSignedImages(pipeline: Pipeline, registry: string, username: string, password: Secret, tag: string, identityToken: Secret, invocationId = "local"): Promise<string[]> {
  const publishedReferences = await publish(pipeline, registry, username, password, tag);
  const sboms = softwareBillsOfMaterials(pipeline);
  const provenance = await provenancePredicates(pipeline, registry, tag, invocationId);
  const imageNames = platformImages(pipeline).map(({ name }) => name);
  const vex = await vexDocuments(pipeline, publishedReferences, new Date().toISOString());
  return Promise.all(
    publishedReferences.map((reference, index) =>
      dag
        .container()
        .from(cosignImage)
        .withSecretVariable("SIGSTORE_ID_TOKEN", identityToken)
        .withSecretVariable("REGISTRY_PASSWORD", password)
        .withFile("/sbom.cdx.json", sboms.file(`${imageNames[index]}.cdx.json`))
        .withFile("/provenance.json", provenance.file(`${imageNames[index]}.provenance.json`))
        .withFile("/vex.json", vex.file(`${imageNames[index]}.openvex.json`))
        .withExec(["sh", "-c", `cosign login ${registryHostOf(registry)} -u ${username} -p "$REGISTRY_PASSWORD"`])
        .withExec(["cosign", "sign", "--yes", reference])
        .withExec(["cosign", "attest", "--yes", "--type", "cyclonedx", "--predicate", "/sbom.cdx.json", reference])
        .withExec(["cosign", "attest", "--yes", "--type", "slsaprovenance1", "--predicate", "/provenance.json", reference])
        .withExec(["cosign", "attest", "--yes", "--type", "openvex", "--predicate", "/vex.json", reference])
        .stdout()
        .then(() => reference),
    ),
  );
}
