export const backupStoreImage = "versity/versitygw:v1.12.0@sha256:6c597c8e9f7aa4ea25ebc1c414349949d1b385a08eac84705e1ec2a876bb8158";
export const backupCredentialsSecret = "pricing-platform-database-backup-credentials";
export const restoredNamespace = "pricing-restored";
export const restoredDatabasesManifest = "/restored-databases.yaml";

const storeName = "backup-store";
const bucket = "pricing-backups";
const port = 7070;

export const backupDestinationPath = `s3://${bucket}/ci`;
export const backupEndpointUrl = `http://${storeName}.${storeName}.svc.cluster.local:${port}`;

export const platformValuesWithBackups = [
  "components.databaseBackups=true",
  `databaseBackups.destinationPath=${backupDestinationPath}`,
  `databaseBackups.endpointURL=${backupEndpointUrl}`,
];

export function backupStoreManifest(): string {
  const labels = { "app.kubernetes.io/name": storeName };
  const fromCredentials = (name: string, key: string) => ({ name, valueFrom: { secretKeyRef: { name: backupCredentialsSecret, key } } });
  return JSON.stringify({
    apiVersion: "v1",
    kind: "List",
    items: [
      {
        apiVersion: "apps/v1",
        kind: "Deployment",
        metadata: { name: storeName, namespace: storeName },
        spec: {
          replicas: 1,
          selector: { matchLabels: labels },
          template: {
            metadata: { labels },
            spec: {
              automountServiceAccountToken: false,
              containers: [
                {
                  name: storeName,
                  image: backupStoreImage,
                  command: ["sh", "-c", `mkdir -p /store/objects/${bucket} /store/metadata && exec versitygw --health /health posix --sidecar /store/metadata /store/objects`],
                  env: [fromCredentials("ROOT_ACCESS_KEY_ID", "ACCESS_KEY_ID"), fromCredentials("ROOT_SECRET_ACCESS_KEY", "ACCESS_SECRET_KEY")],
                  ports: [{ containerPort: port }],
                  readinessProbe: { httpGet: { path: "/health", port }, periodSeconds: 2 },
                  securityContext: { allowPrivilegeEscalation: false, capabilities: { drop: ["ALL"] }, readOnlyRootFilesystem: true, runAsNonRoot: true, runAsUser: 10001 },
                  volumeMounts: [
                    { name: "store", mountPath: "/store" },
                    { name: "temporary", mountPath: "/tmp" },
                  ],
                },
              ],
              securityContext: { fsGroup: 10001 },
              volumes: [
                { name: "store", emptyDir: {} },
                { name: "temporary", emptyDir: {} },
              ],
            },
          },
        },
      },
      {
        apiVersion: "v1",
        kind: "Service",
        metadata: { name: storeName, namespace: storeName },
        spec: { selector: labels, ports: [{ port, targetPort: port }] },
      },
    ],
  });
}

export function backupStoreInstalled(manifestPath: string): string {
  return [
    "set -e",
    "secret_key=$(cat /proc/sys/kernel/random/uuid)",
    `for namespace in ${storeName} ${restoredNamespace}; do kubectl create namespace "$namespace"; done`,
    `for namespace in ${storeName} ${restoredNamespace} pricing; do`,
    `  kubectl --namespace "$namespace" create secret generic ${backupCredentialsSecret} --from-literal=ACCESS_KEY_ID=continuous-integration --from-literal=ACCESS_SECRET_KEY="$secret_key"`,
    "done",
    `kubectl apply --filename ${manifestPath}`,
    `kubectl --namespace ${storeName} rollout status deployment/${storeName} --timeout=5m`,
  ].join("\n");
}

export function restoredDatabasesRendered(imageRegistry: string, imageTag: string): string {
  const values = [
    `image.registry=${imageRegistry}`,
    `image.tag=${imageTag}`,
    "observability.enabled=false",
    "postgres.cloudNativePg.instances=1",
    "postgres.connectionPooler.enabled=false",
    "postgres.backup.enabled=true",
    `postgres.backup.destinationPath=${backupDestinationPath}`,
    `postgres.backup.endpointURL=${backupEndpointUrl}`,
    "postgres.backup.archiveSuffix=-restored",
    "postgres.recovery.fromBackup=true",
  ];
  const templates = ["cluster-generated-secrets", "database-backups", "keycloak-database", "postgres"];
  const render = [
    `helm template pricing-platform ./helm/pricing-platform --namespace ${restoredNamespace}`,
    "--values environments/lightweight-platform-values.yaml",
    ...values.map((value) => `--set ${value}`),
    ...templates.map((template) => `--show-only templates/${template}.yaml`),
    `> ${restoredDatabasesManifest}`,
  ].join(" ");
  return `helm dependency build ./helm/pricing-platform && ${render}`;
}

export function restoreWithDatabaseReport(restore: string): string {
  return [
    `if ${restore}; then exit 0; fi`,
    `for namespace in pricing ${restoredNamespace}; do`,
    `  echo "=== databases of $namespace"`,
    `  kubectl --namespace "$namespace" get clusters.postgresql.cnpg.io,backups.postgresql.cnpg.io,externalsecrets,pods --output wide 2>&1`,
    `  for pod in $(kubectl --namespace "$namespace" get pods --selector cnpg.io/cluster --output name); do echo "=== $namespace/$pod"; kubectl --namespace "$namespace" logs "$pod" --all-containers --tail=40 2>&1; done`,
    "done",
    `kubectl --namespace ${restoredNamespace} get events --sort-by=.lastTimestamp 2>&1 | tail -40`,
    `kubectl --namespace ${storeName} logs deployment/${storeName} --tail=40 2>&1`,
    "kubectl --namespace cnpg-system logs deployment/barman-cloud --tail=40 2>&1",
    "exit 1",
  ].join("\n");
}
