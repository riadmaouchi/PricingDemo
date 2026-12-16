interface Condition {
  status?: string;
  message?: string;
}

export interface Application {
  metadata: { name: string };
  status?: {
    sync?: { status?: string };
    health?: { status?: string };
    conditions?: Condition[];
    operationState?: { message?: string } | null;
  };
}

interface ContainerStatus {
  name: string;
  ready?: boolean;
  state?: { waiting?: { reason?: string; message?: string } };
}

export interface Pod {
  metadata: { name: string; namespace: string };
  status: { phase?: string; initContainerStatuses?: ContainerStatus[]; containerStatuses?: ContainerStatus[]; conditions?: Condition[] };
}

export function applicationsNotDelivered(applications: readonly Application[]): string[] {
  if (applications.length === 0) {
    return ["  no application declared yet"];
  }
  return applications.flatMap((application) => {
    const status = application.status ?? {};
    const sync = status.sync?.status ?? "Unknown";
    const health = status.health?.status ?? "Unknown";
    if (sync === "Synced" && health === "Healthy") {
      return [];
    }
    const conditions = (status.conditions ?? []).map((condition) => (condition.message ?? "").slice(0, 220)).join("; ");
    const operation = (status.operationState?.message ?? "").slice(0, 220);
    return [`  ${application.metadata.name.padEnd(24)} ${sync}/${health}  ${conditions || operation}`];
  });
}

export function waitingReason(pod: Pod): string | undefined {
  const containers = pod.status.containerStatuses;
  for (const container of [...(pod.status.initContainerStatuses ?? []), ...(containers ?? [])]) {
    const waiting = container.state?.waiting;
    if (waiting) {
      return `${container.name}: ${waiting.reason ?? ""} ${(waiting.message ?? "").slice(0, 200)}`;
    }
    if (pod.status.phase === "Running" && !container.ready && containers?.includes(container)) {
      return `${container.name}: not ready`;
    }
  }
  if (pod.status.phase === "Pending") {
    const unsatisfied = (pod.status.conditions ?? []).find((condition) => condition.status === "False");
    return `Pending ${(unsatisfied?.message ?? "").slice(0, 200)}`;
  }
  return undefined;
}

export function podsNotReady(pods: readonly Pod[]): string[] {
  return pods.flatMap((pod) => {
    const reason = waitingReason(pod);
    return reason ? [`  ${pod.metadata.namespace}/${pod.metadata.name} ${reason}`] : [];
  });
}
