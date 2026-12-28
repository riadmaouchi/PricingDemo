import { execFileSync } from "node:child_process";

export const breakablePlatform = process.env.KUBE_CONTEXT ?? "";

function kubectl(...args: string[]): string {
  return execFileSync("kubectl", ["--context", breakablePlatform, "--namespace", "pricing", ...args], {
    encoding: "utf8",
  }).trim();
}

const pricingSilo = "app.kubernetes.io/name=pricing-silo";
const marketDataFeeder = "statefulset/market-data-feeder";

export function loseEveryPricingSilo() {
  kubectl("delete", "pod", "--selector", pricingSilo, "--grace-period=0", "--force");
}

export function pricingSiloReady() {
  kubectl("rollout", "status", "deployment/pricing-silo", "--timeout=3m");
}

export async function withoutMarketData(observe: () => Promise<void>) {
  const replicas = kubectl("get", marketDataFeeder, "--output", "jsonpath={.spec.replicas}");
  kubectl("scale", marketDataFeeder, "--replicas=0");
  try {
    await observe();
  } finally {
    kubectl("scale", marketDataFeeder, `--replicas=${replicas}`);
    kubectl("rollout", "status", marketDataFeeder, "--timeout=3m");
  }
}
