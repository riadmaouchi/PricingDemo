import argparse
import json
import sys

import yaml


def labels_of(release: dict) -> dict[str, str]:
    return dict(pair.split(":", 1) for pair in release.get("labels", "").split(",") if ":" in pair)


def application_for(release: dict, repository: str, revision: str) -> dict:
    managed_namespace_labels = {}
    if labels_of(release).get("podSecurity") == "privileged":
        managed_namespace_labels["pod-security.kubernetes.io/enforce"] = "privileged"
    application = {
        "namespace": "argocd",
        "finalizers": ["resources-finalizer.argocd.argoproj.io/foreground"],
        "project": "pricing-platform",
        "source": {
            "repoURL": repository,
            "targetRevision": revision,
            "path": release["name"],
            "directory": {"recurse": True},
        },
        "destination": {"server": "https://kubernetes.default.svc", "namespace": release["namespace"]},
        "syncPolicy": {
            "automated": {"prune": True, "selfHeal": True},
            "retry": {"limit": 30, "refresh": True, "backoff": {"duration": "15s", "factor": 2, "maxDuration": "3m"}},
            "syncOptions": ["ServerSideApply=true", "ApplyOutOfSyncOnly=true", "SkipDryRunOnMissingResource=true", "CreateNamespace=true"],
        },
    }
    if managed_namespace_labels:
        application["syncPolicy"]["managedNamespaceMetadata"] = {"labels": managed_namespace_labels}
    return application


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("releases")
    parser.add_argument("--repository", required=True)
    parser.add_argument("--revision", required=True)
    arguments = parser.parse_args()

    with open(arguments.releases, encoding="utf-8") as listed:
        releases = [release for release in json.load(listed) if release["installed"]]
    values = {
        "projects": {
            "pricing-platform": {
                "namespace": "argocd",
                "description": "Option pricing platform and its operators",
                "sourceRepos": [arguments.repository],
                "destinations": [{"server": "https://kubernetes.default.svc", "namespace": "*"}],
                "clusterResourceWhitelist": [{"group": "*", "kind": "*"}],
            }
        },
        "applications": {
            release["name"]: application_for(release, arguments.repository, arguments.revision)
            for release in releases
        },
    }
    yaml.safe_dump(values, sys.stdout, sort_keys=False)
    return 0


if __name__ == "__main__":
    sys.exit(main())
