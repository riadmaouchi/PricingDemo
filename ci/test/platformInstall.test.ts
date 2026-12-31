import assert from "node:assert/strict";
import { spawn, spawnSync } from "node:child_process";
import { once } from "node:events";
import { chmodSync, closeSync, mkdtempSync, openSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { delimiter, join } from "node:path";
import { describe, it } from "node:test";
import { clusterReadinessAttempts, helmfileApply, installedWithPodReports, k3sServerWithContainerRuntimeWarnings, notReadyReportIntervalInSeconds, referenceDataReconciledOnce, podsNotReadyReport, releasesThatNeedNoPlatformImage, releaseThatRunsThePlatformImages, scenariosAfterTheSmokeTests, smokeTestPassesOf, smokeTests, smokeTestsWithPlatformReport, throughTheEdge, workloadsReportedAfterFailedSmokeTests, whatHoldsThePods } from "../src/platformInstall.ts";

function installAgainstAnApiServerReadyAfter(refusals: number): { status: number | null; output: string; calls: string[] } {
  const directory = mkdtempSync(join(tmpdir(), "platform-install-"));
  const calls = join(directory, "calls");
  const command = (name: string, body: string) => {
    writeFileSync(join(directory, name), `#!/bin/sh\n${body}\n`);
    chmodSync(join(directory, name), 0o755);
  };
  writeFileSync(calls, "");
  command("sleep", '[ "$1" = 2 ] || exec /bin/sleep 1 >/dev/null 2>&1');
  command("kubectl", `case "$*" in "get --raw /readyz") echo readyz >> "${calls}"; [ "$(grep -c readyz "${calls}")" -gt ${refusals} ];; esac`);
  command("helmfile", `echo install >> "${calls}"`);
  try {
    const run = spawnSync("sh", ["-c", installedWithPodReports(["helmfile", "apply"])], {
      encoding: "utf8",
      env: { ...process.env, PATH: `${directory}${delimiter}${process.env.PATH}` },
      stdio: ["ignore", "pipe", "ignore"],
      timeout: 30_000,
    });
    return { status: run.status, output: run.stdout, calls: readFileSync(calls, "utf8").trim().split("\n") };
  } finally {
    rmSync(directory, { recursive: true, force: true });
  }
}

describe("platform install", () => {
  it("installs only once the API server answers that it is ready", () => {
    const { status, calls } = installAgainstAnApiServerReadyAfter(3);

    assert.equal(status, 0);
    assert.deepEqual(calls, ["readyz", "readyz", "readyz", "readyz", "install"]);
  });

  it("gives up without installing on an API server that never becomes ready", () => {
    const { status, output, calls } = installAgainstAnApiServerReadyAfter(Number.MAX_SAFE_INTEGER);

    assert.equal(status, 1);
    assert.match(output, /never became ready/);
    assert.equal(calls.length, clusterReadinessAttempts);
    assert.ok(!calls.includes("install"));
  });

  it("shows the warnings and errors of the container runtime beside the server, whose exit it keeps", async () => {
    const directory = mkdtempSync(join(tmpdir(), "container-runtime-"));
    const log = join(directory, "containerd", "containerd.log");
    const printed = join(directory, "printed");
    const lines = ["level=info pulled", "level=warning slow", "level=error RunPodSandbox failed"];
    const server = [
      `printf '%s\\n' ${lines.map((line) => `'${line}'`).join(" ")} >> ${log}`,
      `attempt=0; until grep -q RunPodSandbox ${printed} || [ $attempt -ge 100 ]; do attempt=$((attempt + 1)); sleep 0.1; done`,
      "exit 7",
    ].join("\n");
    const output = openSync(printed, "w");
    const cluster = spawn("sh", ["-c", k3sServerWithContainerRuntimeWarnings(log, server)], { detached: true, stdio: ["ignore", output, "ignore"] });
    try {
      const [status] = await once(cluster, "exit");

      assert.equal(status, 7);
      assert.deepEqual(readFileSync(printed, "utf8").trim().split("\n"), ["containerd: level=warning slow", "containerd: level=error RunPodSandbox failed"]);
    } finally {
      process.kill(-(cluster.pid ?? 0), "SIGKILL");
      closeSync(output);
      rmSync(directory, { recursive: true, force: true });
    }
  });

  it("tells what holds the pods when their sandbox stays reserved, once for many refusals", async () => {
    const directory = mkdtempSync(join(tmpdir(), "held-pods-"));
    const log = join(directory, "containerd.log");
    const printed = join(directory, "printed");
    const refusal = "level=error failed to reserve sandbox name";
    const server = [
      `printf '%s\\n' '${refusal}' '${refusal}' '${refusal}' 'level=error last' >> ${log}`,
      `attempt=0; until grep -q last ${printed} || [ $attempt -ge 100 ]; do attempt=$((attempt + 1)); sleep 0.1; done`,
    ].join("\n");
    const output = openSync(printed, "w");
    const cluster = spawn("sh", ["-c", k3sServerWithContainerRuntimeWarnings(log, server, "echo 'held by iptables'")], { detached: true, stdio: ["ignore", output, "ignore"] });
    try {
      await once(cluster, "exit");

      const refused = `containerd: ${refusal}`;
      assert.deepEqual(readFileSync(printed, "utf8").trim().split("\n"), [refused, "held by iptables", refused, refused, "containerd: level=error last"]);
    } finally {
      process.kill(-(cluster.pid ?? 0), "SIGKILL");
      closeSync(output);
      rmSync(directory, { recursive: true, force: true });
    }
  });

  it("reports on the processes and locks of the node with a script a shell can read", () => {
    const { status, stderr } = spawnSync("sh", ["-n"], { input: whatHoldsThePods, encoding: "utf8" });

    assert.equal(stderr, "");
    assert.equal(status, 0);
  });

  it("opens the edge again whenever its tunnel ends, then runs the tests", () => {
    const directory = mkdtempSync(join(tmpdir(), "edge-"));
    const opened = join(directory, "opened");
    writeFileSync(join(directory, "kubectl"), `#!/bin/sh\ncase "$*" in *jsonpath*) printf edge;; *port-forward*) echo opened >> ${opened}; exit 1;; esac\n`, { mode: 0o755 });
    writeFileSync(join(directory, "node"), "#!/bin/sh\nexit 0\n", { mode: 0o755 });

    const run = spawnSync("sh", ["-c", throughTheEdge(`until [ "$(wc -l < ${opened} 2>/dev/null || echo 0)" -ge 3 ]; do sleep 0.1; done; echo tested; kill $!`)], { env: { ...process.env, PATH: `${directory}:${process.env.PATH}` }, encoding: "utf8", timeout: 10_000 });

    assert.equal(run.stdout, "tested\n");
    rmSync(directory, { recursive: true, force: true });
  });

  it("starts the server of the cluster on embedded etcd", () => {
    assert.match(k3sServerWithContainerRuntimeWarnings(), /\nexec k3s server .*--cluster-init$/);
  });

  it("reports the pods not ready with the logs and events of the pricing ones", () => {
    const report = podsNotReadyReport();

    assert.match(report, /^report_pods_not_ready\(\) \{/);
    assert.match(report, /kubectl get pods --all-namespaces --no-headers \| awk/);
    assert.match(report, /kubectl --namespace pricing logs "\$pod" --all-containers --tail=40/);
    assert.match(report, /--field-selector "involvedObject.name=\$pod"/);
    assert.match(report, /ready\[1\] != ready\[2\] && \$3 != "Completed"/);
    assert.match(report, /grep -E -- '-pooler-\|-migrate-database'/);
  });

  it("reports the pods not ready while the install runs and once more when it fails, before the rollback hides them", () => {
    const script = installedWithPodReports(["helmfile", "apply"]);

    assert.ok(script.includes(`(while true; do sleep ${notReadyReportIntervalInSeconds}; report_pods_not_ready; done) &`));
    assert.ok(script.includes('if helmfile apply; then kill "$reporter"; exit 0; fi'));
    assert.ok(script.trimEnd().endsWith('kill "$reporter"\nreport_pods_not_ready\nexit 1'));
  });

  it("reports the page each failed smoke test saw and the logs of the workloads that serve a chain", () => {
    const script = smokeTestsWithPlatformReport("npx playwright test");

    assert.ok(script.startsWith("if npx playwright test; then exit 0; fi"));
    assert.match(script, /test-results\/\*\/error-context\.md/);
    for (const workload of workloadsReportedAfterFailedSmokeTests) {
      assert.ok(script.includes(workload));
    }
    assert.ok(script.endsWith("exit 1"));
  });

  it("plays the smoke tests once on a pull request and twice at night, where an unstable one shows", () => {
    assert.match(smokeTests(smokeTestPassesOf("696")), /--grep @smoke --repeat-each 1 --retries 0 /);
    assert.match(smokeTests(smokeTestPassesOf("")), /--grep @smoke --repeat-each 2 --retries 0 /);

    const workflow = readFileSync(new URL("../../.github/workflows/ci.yml", import.meta.url), "utf8");
    assert.ok(workflow.includes("${{ matrix.group == 'platform' && github.event_name == 'pull_request' && format('--pull-request={0}', github.event.pull_request.number) || '' }}"));
  });

  it("plays the scenarios a pull request changes, and every nightly one at night", () => {
    assert.equal(scenariosAfterTheSmokeTests("712", ""), null);
    assert.equal(
      scenariosAfterTheSmokeTests("712", "deskControls,tradeJourney,a;b"),
      "KUBE_CONTEXT=$(kubectl config current-context) FILMS_THE_SCENARIOS=1 npx playwright test --project chromium --retries 0 --reporter list --grep-invert '@smoke|@calibration' --pass-with-no-tests e2e/deskControls.spec.ts e2e/tradeJourney.spec.ts",
    );
    assert.match(scenariosAfterTheSmokeTests("", "deskControls") ?? "", /--grep @nightly && .* --grep @outage && API_CONFORMANCE_DEPTH=night node \/workspace\/eng\/apiConformanceCommand\.ts$/);
    assert.equal(scenariosAfterTheSmokeTests("712", "apiConformance"), "API_CONFORMANCE_DEPTH=change node /workspace/eng/apiConformanceCommand.ts");
    assert.match(scenariosAfterTheSmokeTests("712", "apiConformance,roles") ?? "", / e2e\/roles\.spec\.ts && API_CONFORMANCE_DEPTH=change /);
  });

  it("reconciles the reference data once and waits for it before the tests read any chain", () => {
    const script = referenceDataReconciledOnce();

    assert.match(script, /create job --from=cronjob\/instruments-api-reconcile-option-chains reference-data-reconciled-once/);
    assert.match(script, /wait --for=condition=complete job\/reference-data-reconciled-once --timeout=10m/);
    assert.ok(script.indexOf("create job") < script.indexOf("wait"));
  });
});


describe("the two steps of the platform install", () => {
  it("cover every release once: all but the platform while its images build, then the platform", () => {
    assert.equal(releasesThatNeedNoPlatformImage.replace("!=", "="), releaseThatRunsThePlatformImages);
    const helmfile = readFileSync(new URL("../../deploy/helmfile.yaml.gotmpl", import.meta.url), "utf8");
    assert.ok(helmfile.includes(`- name: ${releaseThatRunsThePlatformImages.replace("name=", "")}\n`));
  });

  it("read the same values", () => {
    const valuesOf = (selector: string) => helmfileApply(selector, "registry:5000/pricing").filter((argument) => argument !== selector);
    assert.deepEqual(valuesOf(releasesThatNeedNoPlatformImage), valuesOf(releaseThatRunsThePlatformImages));
    assert.ok(valuesOf(releaseThatRunsThePlatformImages).includes("imageRegistry=registry:5000/pricing"));
  });
});
