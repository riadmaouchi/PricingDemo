from platform_applications import application_for


def release(name: str, labels: str = "") -> dict:
    return {"name": name, "namespace": "monitoring", "labels": labels, "installed": True}


def test_an_application_removed_with_its_release_takes_its_resources_with_it():
    application = application_for(release("kube-prometheus-stack"), "oci://registry/pricing/platform-deployment", "local")

    assert application["finalizers"] == ["resources-finalizer.argocd.argoproj.io/foreground"]
    assert application["syncPolicy"]["automated"] == {"prune": True, "selfHeal": True}


def test_a_release_whose_agents_need_the_host_gets_a_privileged_namespace():
    privileged = application_for(release("otel-collector", "podSecurity:privileged"), "oci://registry", "local")
    baseline = application_for(release("gateway"), "oci://registry", "local")

    assert privileged["syncPolicy"]["managedNamespaceMetadata"]["labels"] == {"pod-security.kubernetes.io/enforce": "privileged"}
    assert "managedNamespaceMetadata" not in baseline["syncPolicy"]
