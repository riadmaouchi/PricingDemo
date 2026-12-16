import { output, pause } from "./externalCommands.ts";
import { type Application, applicationsNotDelivered, type Pod, podsNotReady } from "./platformDelivery.ts";

function kubectlItems<Item>(args: readonly string[]): { items: Item[]; unreachable?: string } {
  try {
    return JSON.parse(output("kubectl", ["--request-timeout=30s", ...args, "-o", "json"])) as { items: Item[] };
  } catch (unreachableError) {
    return { items: [], unreachable: String((unreachableError as { stderr?: string }).stderr ?? unreachableError).trim() };
  }
}

export function reportDelivery(): boolean {
  const applications = kubectlItems<Application>(["-n", "argocd", "get", "applications.argoproj.io"]);
  const lines = applications.unreachable !== undefined ? [`  Kubernetes API unreachable: ${applications.unreachable.slice(0, 200)}`] : applicationsNotDelivered(applications.items);
  if (lines.length === 0) {
    console.log("Every application is Synced and Healthy");
    return true;
  }
  console.log(`Applications not delivered yet:\n${lines.join("\n")}`);
  const pods = podsNotReady(kubectlItems<Pod>(["get", "pods", "-A", "--field-selector=status.phase!=Succeeded"]).items);
  if (pods.length > 0) {
    console.log(`Pods not ready:\n${pods.join("\n")}`);
  }
  return false;
}

export async function followPlatformDelivery(timeoutMinutes: number): Promise<void> {
  const deadline = Date.now() + timeoutMinutes * 60_000;
  for (;;) {
    console.log(`\n${new Date().toTimeString().slice(0, 8)}`);
    if (reportDelivery()) {
      return;
    }
    if (Date.now() > deadline) {
      throw new Error(`Platform not delivered after ${timeoutMinutes} minutes; read the logs of the pods listed above`);
    }
    await pause(60);
  }
}

if (import.meta.main) {
  await followPlatformDelivery(Number(process.argv[2] ?? "30"));
}
