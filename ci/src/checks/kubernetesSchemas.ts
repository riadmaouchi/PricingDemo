import { type Container, type Directory, dag } from "@dagger.io/dagger";
import { helmfileImage } from "./checkTools.js";

export const schemasPath = "/schemas";
export const chartKubernetesVersion = "1.34.0";
const environmentKubernetesVersion = "1.37.0";

const kubernetesSchemas = { repository: "https://github.com/yannh/kubernetes-json-schema", commit: "d1c4696e4196b30341bd6831f1eaead0585ce936" };
const customResourceSchemas = { repository: "https://github.com/datreeio/CRDs-catalog", commit: "949aa8790a8382b195262b7b0655f7c91989fb62" };

export const schemaLocations = [
  "-schema-location",
  `${schemasPath}/kubernetes/{{.NormalizedKubernetesVersion}}-standalone{{.StrictSuffix}}/{{.ResourceKind}}{{.KindSuffix}}.json`,
  "-schema-location",
  `${schemasPath}/custom-resources/{{.Group}}/{{.ResourceKind}}_{{.ResourceAPIVersion}}.json`,
];

function fetchedOnce(container: Container, directory: string, { repository, commit }: { repository: string; commit: string }, paths: string[]): Container {
  return container
    .withExec(["git", "init", "--quiet", directory])
    .withWorkdir(directory)
    .withExec(["git", "remote", "add", "origin", repository])
    .withExec(["git", "sparse-checkout", "set", "--no-cone", ...paths])
    .withExec(["git", "fetch", "--quiet", "--depth", "1", "--filter=blob:none", "origin", commit])
    .withExec(["git", "checkout", "--quiet", commit]);
}

export function fetchedSchemas(): Directory {
  const versions = [chartKubernetesVersion, environmentKubernetesVersion].map((version) => `v${version}-standalone-strict`);
  const ofKubernetes = fetchedOnce(dag.container().from(helmfileImage), `${schemasPath}/kubernetes`, kubernetesSchemas, versions.map((version) => `/${version}/`));
  return fetchedOnce(ofKubernetes, `${schemasPath}/custom-resources`, customResourceSchemas, ["/*"])
    .withExec(["ls", ...versions.map((version) => `${schemasPath}/kubernetes/${version}/deployment-apps-v1.json`), `${schemasPath}/custom-resources/postgresql.cnpg.io/cluster_v1.json`])
    .directory(schemasPath)
    .withoutDirectory("kubernetes/.git")
    .withoutDirectory("custom-resources/.git");
}
