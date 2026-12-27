import { clusterOf, contentOf, contentQueryOf, databaseOfCluster, isArchived, type RestoredDatabase, restoreProblemsOf, restoreReport, sameContent, schemaOf, type TableContent, tablesQueryOf } from "./databaseRestore.ts";
import { announce, linesOf, output, outputOrNothing, pause, run } from "./externalCommands.ts";

const kubeContext = process.env.KUBE_CONTEXT;
const manifest = process.env.RESTORED_DATABASES_MANIFEST;
if (!kubeContext || !manifest) {
  throw new Error("this command stops the services of a platform: set KUBE_CONTEXT to the platform it may stop and RESTORED_DATABASES_MANIFEST to the databases to restore");
}
const platformNamespace = "pricing";
const restoredNamespace = "pricing-restored";
const secondsBetweenChecks = 5;
const checksBeforeGivingUp = 120;
const attemptsAtAQuietDatabase = 20;

const kubectl = (namespace: string, ...args: string[]) => ["--context", kubeContext, "--namespace", namespace, ...args];

function answerOf(namespace: string, database: string, ...statements: string[]): string {
  const primary = output("kubectl", kubectl(namespace, "get", "pods", "--selector", `cnpg.io/cluster=${clusterOf(database)},cnpg.io/instanceRole=primary`, "--output", "name"));
  return output("kubectl", kubectl(namespace, "exec", primary, "--container", "postgres", "--", "psql", "--username", "postgres", "--dbname", schemaOf(database), "--no-align", "--tuples-only", "--quiet", "--set", "ON_ERROR_STOP=1", ...statements.flatMap((statement) => ["--command", statement])));
}

function contentReadByTheService(namespace: string, database: string): TableContent[] {
  const tables = linesOf(answerOf(namespace, database, tablesQueryOf(database)));
  return tables.length === 0 ? [] : contentOf(answerOf(namespace, database, `set role ${schemaOf(database)}_runtime`, contentQueryOf(tables)));
}

async function until(what: string, reached: () => boolean): Promise<void> {
  for (let check = 0; check < checksBeforeGivingUp; check++) {
    if (reached()) {
      return;
    }
    await pause(secondsBetweenChecks);
  }
  throw new Error(`${what} was never reached`);
}

function hasCompletedBackup(namespace: string, database: string): boolean {
  const backups = outputOrNothing("kubectl", kubectl(namespace, "get", "backups.postgresql.cnpg.io", "--output", 'jsonpath={range .items[*]}{.spec.cluster.name}={.status.phase}{"\\n"}{end}'));
  return linesOf(backups).includes(`${clusterOf(database)}=completed`);
}

async function contentOnceArchived(database: string): Promise<TableContent[]> {
  for (let attempt = 0; attempt < attemptsAtAQuietDatabase; attempt++) {
    const content = contentReadByTheService(platformNamespace, database);
    const lastWrite = answerOf(platformNamespace, database, "select pg_walfile_name(pg_switch_wal())");
    await until(`the archive of the last write of ${database}`, () => isArchived(answerOf(platformNamespace, database, "select last_archived_wal from pg_stat_archiver"), lastWrite));
    if (sameContent(content, contentReadByTheService(platformNamespace, database))) {
      return content;
    }
  }
  throw new Error(`${database} is still written although its services are stopped`);
}

const databases = linesOf(output("kubectl", kubectl(platformNamespace, "get", "scheduledbackups.postgresql.cnpg.io", "--output", 'jsonpath={range .items[*]}{.spec.cluster.name}{"\\n"}{end}'))).map(databaseOfCluster);
if (databases.length === 0) {
  throw new Error("no database of this platform is backed up");
}

announce(`Waiting for the first backup of ${databases.join(", ")}`);
for (const database of databases) {
  await until(`a completed backup of ${database}`, () => hasCompletedBackup(platformNamespace, database));
}

announce("Stopping the services, so that the databases can be compared");
const services = linesOf(output("kubectl", kubectl(platformNamespace, "get", "deployments", "--output", "name"))).filter((deployment) => !deployment.includes("-pooler-"));
run("kubectl", kubectl(platformNamespace, "scale", ...services, "--replicas=0"));
for (const job of linesOf(output("kubectl", kubectl(platformNamespace, "get", "cronjobs", "--output", "name")))) {
  run("kubectl", kubectl(platformNamespace, "patch", job, "--patch", '{"spec":{"suspend":true}}'));
}
const sources = new Map<string, TableContent[]>();
for (const database of databases) {
  sources.set(database, await contentOnceArchived(database));
}

announce("Restoring every database from its backups, beside the platform");
const startedAt = performance.now();
run("kubectl", kubectl(restoredNamespace, "apply", "--filename", manifest));
run("kubectl", kubectl(restoredNamespace, "wait", "--for=condition=Ready", "clusters.postgresql.cnpg.io", "--all", "--timeout=15m"));
const restoreSeconds = (performance.now() - startedAt) / 1000;

const restored: RestoredDatabase[] = databases.map((name) => ({ name, source: sources.get(name) ?? [], restored: contentReadByTheService(restoredNamespace, name) }));
console.log(`\n${restoreReport(restored, restoreSeconds)}\n`);
const problems = restored.flatMap(restoreProblemsOf);
if (problems.length > 0) {
  throw new Error(problems.join("\n"));
}

announce("Waiting for the restored databases to be backed up in turn");
for (const database of databases) {
  await until(`a completed backup of the restored ${database}`, () => hasCompletedBackup(restoredNamespace, database));
}
