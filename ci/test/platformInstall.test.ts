import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { installedWithPodReports, notReadyReportIntervalInSeconds, referenceDataReconciledOnce, podsNotReadyReport, smokeTestsWithPlatformReport, workloadsReportedAfterFailedSmokeTests } from "../src/platformInstall.ts";

describe("platform install", () => {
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

  it("reconciles the reference data once and waits for it before the tests read any chain", () => {
    const script = referenceDataReconciledOnce();

    assert.match(script, /create job --from=cronjob\/instruments-api-reconcile-option-chains reference-data-reconciled-once/);
    assert.match(script, /wait --for=condition=complete job\/reference-data-reconciled-once --timeout=10m/);
    assert.ok(script.indexOf("create job") < script.indexOf("wait"));
  });
});

