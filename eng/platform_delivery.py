import json
import subprocess
import sys


def kubectl_json(*arguments: str) -> dict:
    completed = subprocess.run(["kubectl", "--request-timeout=30s", *arguments, "-o", "json"], capture_output=True, text=True)
    if completed.returncode != 0:
        return {"items": [], "unreachable": completed.stderr.strip()}
    return json.loads(completed.stdout)


def applications_not_delivered() -> list[str]:
    listed = kubectl_json("-n", "argocd", "get", "applications.argoproj.io")
    if "unreachable" in listed:
        return [f"  Kubernetes API unreachable: {listed['unreachable'][:200]}"]
    lines = []
    for application in listed["items"]:
        status = application.get("status", {})
        sync = status.get("sync", {}).get("status", "Unknown")
        health = status.get("health", {}).get("status", "Unknown")
        if (sync, health) == ("Synced", "Healthy"):
            continue
        conditions = "; ".join(condition.get("message", "")[:220] for condition in status.get("conditions", []))
        operation = (status.get("operationState") or {}).get("message", "")[:220]
        name = application["metadata"]["name"]
        lines.append(f"  {name:<24} {sync}/{health}  {conditions or operation}")
    if not listed["items"]:
        lines.append("  no application declared yet")
    return lines


def waiting_reason(pod: dict) -> str | None:
    statuses = pod["status"].get("initContainerStatuses", []) + pod["status"].get("containerStatuses", [])
    for container in statuses:
        waiting = container.get("state", {}).get("waiting")
        if waiting:
            return f"{container['name']}: {waiting.get('reason', '')} {waiting.get('message', '')[:200]}"
        if pod["status"].get("phase") == "Running" and not container.get("ready", False) and "containerStatuses" in pod["status"]:
            if container in pod["status"]["containerStatuses"]:
                return f"{container['name']}: not ready"
    if pod["status"].get("phase") == "Pending":
        unsatisfied = next((condition for condition in pod["status"].get("conditions", []) if condition.get("status") == "False"), {})
        return f"Pending {unsatisfied.get('message', '')[:200]}"
    return None


def pods_not_ready() -> list[str]:
    listed = kubectl_json("get", "pods", "-A", "--field-selector=status.phase!=Succeeded")
    lines = []
    for pod in listed["items"]:
        reason = waiting_reason(pod)
        if reason:
            lines.append(f"  {pod['metadata']['namespace']}/{pod['metadata']['name']} {reason}")
    return lines


def main() -> int:
    applications = applications_not_delivered()
    if not applications:
        print("Every application is Synced and Healthy")
        return 0
    print("Applications not delivered yet:")
    print("\n".join(applications))
    pods = pods_not_ready()
    if pods:
        print("Pods not ready:")
        print("\n".join(pods))
    return 1


if __name__ == "__main__":
    sys.exit(main())
