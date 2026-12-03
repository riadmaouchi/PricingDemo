import argparse
import json
import sys
from pathlib import Path
from dataclasses import dataclass, field

import yaml

CLUSTER_SCOPED_KINDS = {
    "Namespace", "CustomResourceDefinition", "ClusterRole", "ClusterRoleBinding", "StorageClass",
    "PriorityClass", "MutatingWebhookConfiguration", "ValidatingWebhookConfiguration", "APIService",
    "IngressClass", "RuntimeClass", "CSIDriver", "PersistentVolume", "GatewayClass", "ClusterIssuer",
    "ClusterPolicy", "ValidatingAdmissionPolicy", "ValidatingAdmissionPolicyBinding",
    "MutatingAdmissionPolicy", "MutatingAdmissionPolicyBinding", "ClusterImagePolicy", "ClusterSecretStore",
}
NAMESPACES_EXISTING_BEFORE_ANY_SYNC = {"default", "kube-system", "kube-public", "kube-node-lease"}
NAMESPACES_EXEMPT_FROM_POD_SECURITY = {"kube-system"}
POD_SECURITY_LEVELS = ["restricted", "baseline", "privileged"]
BASELINE_ALLOWED_CAPABILITIES = {
    "AUDIT_WRITE", "CHOWN", "DAC_OVERRIDE", "FOWNER", "FSETID", "KILL", "MKNOD", "NET_BIND_SERVICE",
    "SETFCAP", "SETGID", "SETPCAP", "SETUID", "SYS_CHROOT",
}
WORKLOAD_KINDS = {"Deployment", "StatefulSet", "DaemonSet", "ReplicaSet", "Job", "CronJob", "Pod"}


class TolerantLoader(yaml.SafeLoader):
    pass


TolerantLoader.add_constructor("tag:yaml.org,2002:value", lambda loader, node: loader.construct_scalar(node))


@dataclass
class DeploymentFindings:
    environment: str
    problems: list[str] = field(default_factory=list)

    def report(self, problem: str) -> None:
        self.problems.append(f"[{self.environment}] {problem}")


def load_resources(path: str) -> list[dict]:
    rendered = Path(path)
    files = sorted(rendered.rglob("*.yaml")) if rendered.is_dir() else [rendered]
    resources = []
    for file in files:
        with file.open(encoding="utf-8") as manifest:
            resources.extend(document for document in yaml.load_all(manifest, Loader=TolerantLoader) if isinstance(document, dict) and "kind" in document)
    return resources


def describe(resource: dict) -> str:
    metadata = resource.get("metadata") or {}
    return f"{resource['kind']} {metadata.get('namespace', '-')}/{metadata.get('name', '?')}"


def namespace_of(resource: dict) -> str | None:
    return (resource.get("metadata") or {}).get("namespace")


def annotations_of(resource: dict) -> dict:
    return (resource.get("metadata") or {}).get("annotations") or {}


def pod_template_of(resource: dict) -> dict | None:
    kind = resource["kind"]
    spec = resource.get("spec") or {}
    if kind == "Pod":
        return {"metadata": resource.get("metadata") or {}, "spec": spec}
    if kind == "CronJob":
        return ((spec.get("jobTemplate") or {}).get("spec") or {}).get("template")
    if kind in WORKLOAD_KINDS:
        return spec.get("template")
    return None


def rendered_namespaces(resources: list[dict]) -> dict[str, dict]:
    return {resource["metadata"]["name"]: resource for resource in resources if resource["kind"] == "Namespace"}


def is_helm_test(resource: dict) -> bool:
    return "test" in annotations_of(resource).get("helm.sh/hook", "")


def check_every_namespaced_resource_names_its_namespace(resources: list[dict], findings: DeploymentFindings) -> None:
    for resource in resources:
        if resource["kind"] not in CLUSTER_SCOPED_KINDS and not is_helm_test(resource) and not namespace_of(resource):
            findings.report(f"{describe(resource)} has no namespace: a multi-namespace Argo CD application cannot place it")


def check_every_namespace_exists(resources: list[dict], namespaces_created_by_applications: set[str], findings: DeploymentFindings) -> None:
    available = set(rendered_namespaces(resources)) | NAMESPACES_EXISTING_BEFORE_ANY_SYNC | namespaces_created_by_applications
    missing: dict[str, int] = {}
    for resource in resources:
        namespace = namespace_of(resource)
        if namespace and namespace not in available:
            missing[namespace] = missing.get(namespace, 0) + 1
    for namespace, count in sorted(missing.items()):
        findings.report(f"namespace {namespace} is used by {count} resources but never created")


def pod_security_violations(template: dict) -> list[str]:
    spec = template.get("spec") or {}
    violations = []
    for host_namespace in ("hostNetwork", "hostPID", "hostIPC"):
        if spec.get(host_namespace):
            violations.append(host_namespace)
    for volume in spec.get("volumes") or []:
        if "hostPath" in volume:
            violations.append(f"hostPath volume {volume.get('name')}")
    for container in (spec.get("initContainers") or []) + (spec.get("containers") or []):
        security = container.get("securityContext") or {}
        if security.get("privileged"):
            violations.append(f"privileged container {container.get('name')}")
        added = set((security.get("capabilities") or {}).get("add") or []) - BASELINE_ALLOWED_CAPABILITIES
        if added:
            violations.append(f"capabilities {sorted(added)} on {container.get('name')}")
        for port in container.get("ports") or []:
            if port.get("hostPort"):
                violations.append(f"hostPort {port['hostPort']} on {container.get('name')}")
    return violations


def enforced_pod_security(namespace: str, namespaces: dict[str, dict], privileged_namespaces: set[str], cluster_default: str) -> str:
    if namespace in NAMESPACES_EXEMPT_FROM_POD_SECURITY or namespace in privileged_namespaces:
        return "privileged"
    labels = ((namespaces.get(namespace) or {}).get("metadata") or {}).get("labels") or {}
    return labels.get("pod-security.kubernetes.io/enforce", cluster_default)


def check_pods_respect_pod_security(resources: list[dict], privileged_namespaces: set[str], cluster_default: str, findings: DeploymentFindings) -> None:
    namespaces = rendered_namespaces(resources)
    for resource in resources:
        template = pod_template_of(resource)
        namespace = namespace_of(resource)
        if not template or not namespace:
            continue
        if enforced_pod_security(namespace, namespaces, privileged_namespaces, cluster_default) == "privileged":
            continue
        violations = pod_security_violations(template)
        if violations:
            findings.report(f"{describe(resource)} violates Pod Security baseline enforced on {namespace}: {', '.join(violations)}")


def operator_managed_pod_labels(resource: dict) -> list[dict]:
    kind = resource["kind"]
    name = resource["metadata"]["name"]
    spec = resource.get("spec") or {}
    inherited = (spec.get("inheritedMetadata") or {}).get("labels") or {}
    if kind == "Cluster" and resource.get("apiVersion", "").startswith("postgresql.cnpg.io"):
        return [{**inherited, "cnpg.io/cluster": name, "cnpg.io/podRole": "instance", "app.kubernetes.io/name": "postgresql"}]
    if kind == "Pooler":
        template_labels = ((spec.get("template") or {}).get("metadata") or {}).get("labels") or {}
        cluster = (spec.get("cluster") or {}).get("name", "")
        return [{**template_labels, "cnpg.io/poolerName": name, "cnpg.io/podRole": "pooler", "cnpg.io/cluster": cluster, "app.kubernetes.io/name": "postgresql"}]
    return []


def pod_labels_by_namespace(resources: list[dict]) -> dict[str, list[dict]]:
    labels: dict[str, list[dict]] = {}
    for resource in resources:
        namespace = namespace_of(resource)
        if not namespace:
            continue
        template = pod_template_of(resource)
        if template:
            labels.setdefault(namespace, []).append((template.get("metadata") or {}).get("labels") or {})
        for operator_labels in operator_managed_pod_labels(resource):
            labels.setdefault(namespace, []).append(operator_labels)
    return labels


def selector_matches(selector: dict, labels: dict) -> bool:
    for key, value in (selector.get("matchLabels") or {}).items():
        if labels.get(key) != value:
            return False
    for expression in selector.get("matchExpressions") or []:
        key, operator, values = expression["key"], expression["operator"], expression.get("values") or []
        if operator == "In" and labels.get(key) not in values:
            return False
        if operator == "NotIn" and labels.get(key) in values:
            return False
        if operator == "Exists" and key not in labels:
            return False
        if operator == "DoesNotExist" and key in labels:
            return False
    return True


def check_network_policies_select_real_pods(resources: list[dict], findings: DeploymentFindings) -> None:
    pods = pod_labels_by_namespace(resources)
    for policy in (resource for resource in resources if resource["kind"] == "NetworkPolicy"):
        namespace = namespace_of(policy)
        candidates = pods.get(namespace, [])
        spec = policy.get("spec") or {}
        target = spec.get("podSelector") or {}
        if target and not any(selector_matches(target, labels) for labels in candidates):
            findings.report(f"{describe(policy)} protects no pod: podSelector {target} matches nothing in {namespace}")
        for rule in spec.get("ingress") or []:
            for peer in rule.get("from") or []:
                source = peer.get("podSelector")
                if source and "namespaceSelector" not in peer and not any(selector_matches(source, labels) for labels in candidates):
                    findings.report(f"{describe(policy)} allows a source that does not exist: podSelector {source} matches nothing in {namespace}")


def check_database_migrations_wait_for_their_database(resources: list[dict], findings: DeploymentFindings) -> None:
    for resource in resources:
        if resource["kind"] == "Job" and "migrate-database" in resource["metadata"]["name"]:
            annotations = annotations_of(resource)
            runs_after_databases = annotations.get("argocd.argoproj.io/hook") == "Sync" or int(annotations.get("argocd.argoproj.io/sync-wave", "0")) >= 1
            if not runs_after_databases or "helm.sh/hook" in annotations:
                findings.report(f"{describe(resource)} must run in Argo CD wave 1 or later, without Helm hook, so it runs after its database exists")


def load_releases(path: str | None) -> list[dict]:
    if not path:
        return []
    with open(path, encoding="utf-8") as listed:
        return [release for release in json.load(listed) if release["installed"]]


def privileged_namespaces_of(releases: list[dict]) -> set[str]:
    return {release["namespace"] for release in releases if "podSecurity:privileged" in release.get("labels", "")}


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("rendered")
    parser.add_argument("--environment", required=True)
    parser.add_argument("--delivered-by-argo-cd", action="store_true")
    parser.add_argument("--cluster-pod-security", default="baseline", choices=POD_SECURITY_LEVELS)
    parser.add_argument("--namespace-created-outside", action="append", default=[])
    parser.add_argument("--releases")
    arguments = parser.parse_args()

    resources = load_resources(arguments.rendered)
    releases = load_releases(arguments.releases)
    findings = DeploymentFindings(arguments.environment)
    check_pods_respect_pod_security(resources, privileged_namespaces_of(releases), arguments.cluster_pod_security, findings)
    check_network_policies_select_real_pods(resources, findings)
    if arguments.delivered_by_argo_cd:
        application_namespaces = {release["namespace"] for release in releases} | set(arguments.namespace_created_outside)
        check_every_namespaced_resource_names_its_namespace(resources, findings)
        check_every_namespace_exists(resources, application_namespaces, findings)
        check_database_migrations_wait_for_their_database(resources, findings)

    for problem in findings.problems:
        print(problem)
    print(f"[{arguments.environment}] {len(resources)} resources checked, {len(findings.problems)} problems")
    return 1 if findings.problems else 0


if __name__ == "__main__":
    sys.exit(main())
