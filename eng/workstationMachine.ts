import { parse, stringify } from "yaml";

interface Variable {
  name: string;
  value?: string;
}
interface StaticPod {
  spec: { containers: { env?: Variable[] }[] };
}

export function withApiServerMemoryLimit(manifest: string, limit: string): string | undefined {
  const pod = parse(manifest) as StaticPod;
  const container = pod.spec.containers[0];
  if (container === undefined) {
    throw new Error("the kube-apiserver manifest has no container");
  }
  const environment = container.env ?? [];
  if (environment.some((variable) => variable.name === "GOMEMLIMIT" && variable.value === limit)) {
    return undefined;
  }
  container.env = [...environment.filter((variable) => variable.name !== "GOMEMLIMIT"), { name: "GOMEMLIMIT", value: limit }];
  return stringify(pod);
}

export function hubbleConverged(choice: "on" | "off", releaseReady: string, relayReplicas: string): boolean {
  return releaseReady === "True" && (choice === "on" ? relayReplicas === "1" : relayReplicas === "");
}
