import { spawnSync } from "node:child_process";
import { existsSync, readdirSync, readFileSync, rmSync, statfsSync } from "node:fs";
import { join } from "node:path";
import { installedTool } from "./installedTools.ts";
import { announce, linesOf, output, outputOrNothing, quietly, repositoryRoot, stateDirectory, succeeds } from "./externalCommands.ts";
import { podmanMachine } from "./workstationClock.ts";
import { clusterNodes } from "./workstationNodes.ts";
import { daggerCacheDecision, deliveredTagsOf, manifestMediaTypes, obsoleteBuildTags, trimOutcome } from "./workstationCleaning.ts";

const registryName = "pricing-registry";
const registryUrl = `http://127.0.0.1:${process.env.PRICING_REGISTRY_PORT ?? "5101"}`;
const maximumDaggerCacheGigabytes = Number(process.env.PRICING_MAXIMUM_DAGGER_CACHE_GIGABYTES ?? "15");

export const freeGigabytes = () => {
  const disk = statfsSync(repositoryRoot);
  return Math.floor((disk.bavail * disk.bsize) / 1024 ** 3);
};
const machineIsRunning = () => outputOrNothing("podman", ["machine", "inspect", podmanMachine, "--format", "{{.State}}"]) === "running";

function trimMachineDisk(): void {
  const trimmed = spawnSync(installedTool("podman"), ["machine", "ssh", podmanMachine, "sudo fstrim --all --verbose"], { encoding: "utf8" });
  console.log(trimOutcome(trimmed.status, `${trimmed.stdout ?? ""}${trimmed.stderr ?? ""}`));
}

function regenerableOutputs(): void {
  for (const project of readdirSync(join(repositoryRoot, "tests"))) {
    rmSync(join(repositoryRoot, "tests", project, "StrykerOutput"), { recursive: true, force: true });
  }
  for (const path of ["web/test-results", "web/playwright-report", "web/reports/mutation", "web/.stryker-tmp", ".local/workstation-render.yaml"]) {
    rmSync(join(repositoryRoot, path), { recursive: true, force: true });
  }
  const rendered = join(stateDirectory, "rendered");
  if (existsSync(rendered)) {
    for (const entry of readdirSync(rendered).filter((name) => name.endsWith(".yaml"))) {
      rmSync(join(rendered, entry), { force: true });
    }
  }
}

function daggerCaches(): void {
  const socket = output("podman", ["machine", "inspect", podmanMachine, "--format", "{{.ConnectionInfo.PodmanSocket.Path}}"]);
  for (const engine of linesOf(outputOrNothing("podman", ["ps", "--all", "--filter", "name=dagger-engine", "--format", "{{.Names}}"]))) {
    const volume = outputOrNothing("podman", ["inspect", engine, "--format", '{{range .Mounts}}{{if eq .Destination "/var/lib/dagger"}}{{.Name}}{{end}}{{end}}']);
    const mountpoint = volume ? outputOrNothing("podman", ["volume", "inspect", volume, "--format", "{{.Mountpoint}}"]) : "";
    const kilobytes = mountpoint ? Number(outputOrNothing("podman", ["machine", "ssh", podmanMachine, `sudo du -sk ${mountpoint}`]).split(/\s+/)[0]) : Number.NaN;
    const gigabytes = Number.isNaN(kilobytes) ? undefined : Math.floor(kilobytes / 1024 ** 2);
    const restarts = Number(outputOrNothing("podman", ["inspect", engine, "--format", "{{.RestartCount}}"]) || "0");
    const decision = daggerCacheDecision(restarts, gigabytes, maximumDaggerCacheGigabytes);
    if (decision === "remove-restarting-engine") {
      quietly("podman", ["rm", "--force", engine]);
      if (volume) {
        quietly("podman", ["volume", "rm", "--force", volume]);
      }
      console.log(`removed ${engine} and its ${gigabytes ?? "?"} GB cache (restarted ${restarts} times)`);
    } else if (decision === "prune-above-cap" && succeeds("timeout", ["300", "dagger", "core", "engine", "local-cache", "prune"], { env: { DOCKER_HOST: `unix://${socket}`, DAGGER_NO_NAG: "1" } })) {
      console.log(`pruned the ${gigabytes} GB cache of ${engine}, above the ${maximumDaggerCacheGigabytes} GB cap`);
    } else {
      console.log(`kept the ${gigabytes ?? "?"} GB cache of ${engine}: Dagger calls reuse it`);
    }
  }
}

async function registryJson<Answer>(path: string): Promise<Answer> {
  const response = await fetch(`${registryUrl}${path}`);
  if (!response.ok) {
    throw new Error(`registry answered ${response.status} for ${path}`);
  }
  return (await response.json()) as Answer;
}

async function obsoleteRegistryImages(): Promise<void> {
  const deletionsEnabled = linesOf(outputOrNothing("podman", ["inspect", registryName, "--format", "{{range .Config.Env}}{{println .}}{{end}}"])).includes("REGISTRY_STORAGE_DELETE_ENABLED=true");
  const reachable = deletionsEnabled && (await fetch(`${registryUrl}/v2/`).then((response) => response.ok).catch(() => false));
  if (!reachable) {
    console.log(`Registry ${registryName} does not allow deletions yet; the next platform:create recreates it with deletions enabled`);
    return;
  }
  const kept = deliveredTagsOf(["image-tags.yaml", "image-tags.previous.yaml"].map((name) => join(stateDirectory, name)).filter(existsSync).map((file) => readFileSync(file, "utf8")));
  let removed = 0;
  for (const repository of (await registryJson<{ repositories?: string[] }>("/v2/_catalog?n=1000")).repositories ?? []) {
    for (const tag of obsoleteBuildTags((await registryJson<{ tags?: string[] | null }>(`/v2/${repository}/tags/list`)).tags ?? [], kept)) {
      const head = await fetch(`${registryUrl}/v2/${repository}/manifests/${tag}`, { method: "HEAD", headers: { Accept: manifestMediaTypes } });
      const digest = head.headers.get("docker-content-digest");
      if (digest && (await fetch(`${registryUrl}/v2/${repository}/manifests/${digest}`, { method: "DELETE" })).ok) {
        console.log(`removed ${repository}:${tag}`);
        removed++;
      }
    }
  }
  if (removed > 0 && !succeeds("podman", ["exec", registryName, "registry", "garbage-collect", "/etc/distribution/config.yml", "--delete-untagged"])) {
    console.log("registry garbage collection failed; layers are reclaimed on the next cleaning");
  }
}

export async function cleanWorkstation(): Promise<void> {
  announce(`Free space on the workstation before cleaning: ${freeGigabytes()} GB`);
  if (machineIsRunning() && freeGigabytes() < 5) {
    announce("Less than 5 GB free: space freed inside the machine handed back to macOS first");
    trimMachineDisk();
  }
  announce("Regenerable outputs of the repository (mutation reports, browser test results, former single-file renders), keeping the incremental mutation results");
  regenerableOutputs();
  if (!machineIsRunning()) {
    announce(`Podman machine ${podmanMachine} is stopped: its disk is cleaned the next time it runs`);
    announce(`Free space on the workstation after cleaning: ${freeGigabytes()} GB`);
    return;
  }
  announce(`Dagger engine cache (at most ${maximumDaggerCacheGigabytes} GB, rebuilt on the next Dagger call)`);
  daggerCaches();
  announce("Images neither delivered now nor in the previous delivery, removed from the local registry");
  await obsoleteRegistryImages();
  announce("Images the running cluster nodes no longer use");
  for (const node of clusterNodes()) {
    if (succeeds("podman", ["exec", node, "crictl", "rmi", "--prune"])) {
      console.log(`pruned ${node}`);
    }
  }
  announce("Podman images no container uses");
  if (!succeeds("podman", ["image", "prune", "--all", "--force"])) {
    console.log("some images are still held by a container (podman ps --all --external): kept, cleaning goes on");
  }
  announce("Space freed inside the machine handed back to macOS");
  trimMachineDisk();
  announce(`Free space on the workstation after cleaning: ${freeGigabytes()} GB`);
}

if (import.meta.main) {
  await cleanWorkstation();
}
