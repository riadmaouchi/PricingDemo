import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { backupCredentialsSecret, backupDestinationPath, backupEndpointUrl, backupStoreInstalled, backupStoreManifest, platformValuesWithBackups, restoredDatabasesRendered, restoreWithDatabaseReport } from "../src/databaseBackupStore.ts";
import { helmfileApply } from "../src/platformInstall.ts";

describe("backups of the platform installed in CI", () => {
  it("serves the bucket the platform writes to, at the address it is given", () => {
    const [deployment, service] = JSON.parse(backupStoreManifest()).items;
    const [container] = deployment.spec.template.spec.containers;

    assert.equal(backupEndpointUrl, `http://${service.metadata.name}.${service.metadata.namespace}.svc.cluster.local:${service.spec.ports[0].port}`);
    assert.ok(container.command[2].includes(`/store/objects/${backupDestinationPath.split("/")[2]} `));
    assert.match(container.image, /@sha256:[0-9a-f]{64}$/);
  });

  it("gives every namespace the same credentials, generated in the cluster", () => {
    const script = backupStoreInstalled("/store.json");

    assert.match(script, /for namespace in backup-store pricing-restored pricing; do/);
    assert.ok(script.includes(`secret generic ${backupCredentialsSecret}`) && script.includes("/proc/sys/kernel/random/uuid"));
  });

  it("turns the backups on only for the platform that asks for them", () => {
    assert.ok(helmfileApply("name=x", "registry", platformValuesWithBackups).includes("components.databaseBackups=true"));
    assert.ok(!helmfileApply("name=x", "registry").includes("components.databaseBackups=true"));
  });

  it("shows the databases of both namespaces when a restore fails, and keeps the failure", () => {
    const script = restoreWithDatabaseReport("node restore.ts");

    assert.ok(script.startsWith("if node restore.ts; then exit 0; fi") && script.endsWith("exit 1"));
    assert.match(script, /for namespace in pricing pricing-restored; do/);
  });

  it("restores beside the platform, into an archive of its own", () => {
    const command = restoredDatabasesRendered("registry:5000/pricing", "local");

    assert.match(command, /^helm dependency build .* && helm template /);
    assert.ok(command.includes("--namespace pricing-restored") && command.includes("postgres.recovery.fromBackup=true") && command.includes("postgres.backup.archiveSuffix=-restored"));
  });
});
