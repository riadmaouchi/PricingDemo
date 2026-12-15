export const buildType = "https://github.com/pricing/pricing-platform/ci/publish-signed-images@v1";
export const builderId = "https://github.com/pricing/pricing-platform/ci@v1";

export interface PublishedImage {
  name: string;
  baseImage?: string;
  baseDigest?: string;
}

export interface ProvenanceRun {
  registry: string;
  tag: string;
  sourceDigest: string;
  invocationId: string;
  startedOn: string;
  finishedOn: string;
}

const bareDigest = (digest: string) => digest.replace(/^sha256:/, "");

export function resolvedDependencies(sourceDigest: string, baseImage = "", baseDigest = "") {
  const source = { uri: "pricing-platform-source", digest: { sha256: bareDigest(sourceDigest) } };
  if (!baseImage) {
    return [source];
  }
  return [source, baseDigest ? { uri: `oci://${baseImage}`, digest: { sha256: bareDigest(baseDigest) } } : { uri: `oci://${baseImage}` }];
}

export function provenancePredicate(image: PublishedImage, run: ProvenanceRun) {
  return {
    buildDefinition: {
      buildType,
      externalParameters: { registry: run.registry, image: image.name, tag: run.tag },
      internalParameters: { daggerFunction: "publish-signed-images" },
      resolvedDependencies: resolvedDependencies(run.sourceDigest, image.baseImage, image.baseDigest),
    },
    runDetails: {
      builder: { id: builderId },
      metadata: { invocationId: run.invocationId, startedOn: run.startedOn, finishedOn: run.finishedOn },
    },
  };
}
