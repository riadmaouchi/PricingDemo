from deployment_checks import (
    DeploymentFindings,
    check_database_migrations_wait_for_their_database,
    check_every_namespace_exists,
    check_every_namespaced_resource_names_its_namespace,
    check_network_policies_select_real_pods,
    check_pods_respect_pod_security,
)


def deployment(name: str, namespace: str, labels: dict, pod_spec: dict | None = None) -> dict:
    return {
        "kind": "Deployment",
        "metadata": {"name": name, "namespace": namespace},
        "spec": {"template": {"metadata": {"labels": labels}, "spec": pod_spec or {"containers": [{"name": name}]}}},
    }


def network_policy(target: dict, sources: list[dict]) -> dict:
    return {
        "kind": "NetworkPolicy",
        "metadata": {"name": "allow-to-pooler", "namespace": "pricing"},
        "spec": {"podSelector": {"matchLabels": target}, "ingress": [{"from": [{"podSelector": {"matchLabels": source}} for source in sources]}]},
    }


def pooler(name: str) -> dict:
    return {"kind": "Pooler", "apiVersion": "postgresql.cnpg.io/v1", "metadata": {"name": name, "namespace": "pricing"}, "spec": {"cluster": {"name": "instruments-db"}}}


def findings() -> DeploymentFindings:
    return DeploymentFindings("test")


def test_a_policy_selecting_the_pooler_by_application_name_protects_nothing():
    resources = [pooler("instruments-db-pooler-rw"), deployment("instruments-api", "pricing", {"app.kubernetes.io/name": "instruments-api"}),
                 network_policy({"app.kubernetes.io/name": "instruments-db-pooler"}, [{"app.kubernetes.io/name": "instruments-api"}])]
    result = findings()
    check_network_policies_select_real_pods(resources, result)
    assert len(result.problems) == 1
    assert "protects no pod" in result.problems[0]


def test_a_policy_selecting_the_pooler_by_its_operator_label_is_accepted():
    resources = [pooler("instruments-db-pooler-rw"), deployment("instruments-api", "pricing", {"app.kubernetes.io/name": "instruments-api"}),
                 network_policy({"cnpg.io/poolerName": "instruments-db-pooler-rw"}, [{"app.kubernetes.io/name": "instruments-api"}])]
    result = findings()
    check_network_policies_select_real_pods(resources, result)
    assert result.problems == []


def test_a_policy_allowing_a_source_that_does_not_exist_is_reported():
    resources = [pooler("instruments-db-pooler-rw"),
                 network_policy({"cnpg.io/poolerName": "instruments-db-pooler-rw"}, [{"app.kubernetes.io/name": "instrument-api"}])]
    result = findings()
    check_network_policies_select_real_pods(resources, result)
    assert len(result.problems) == 1
    assert "source that does not exist" in result.problems[0]


def test_a_host_path_volume_violates_baseline_pod_security():
    agent = deployment("node-agent", "monitoring", {}, {"containers": [{"name": "agent"}], "volumes": [{"name": "logs", "hostPath": {"path": "/var/log"}}]})
    result = findings()
    check_pods_respect_pod_security([agent], set(), "baseline", result)
    assert len(result.problems) == 1
    assert "hostPath volume logs" in result.problems[0]


def test_a_namespace_of_a_privileged_release_may_mount_the_host():
    agent = deployment("node-agent", "monitoring", {}, {"containers": [{"name": "agent"}], "volumes": [{"name": "logs", "hostPath": {"path": "/var/log"}}]})
    result = findings()
    check_pods_respect_pod_security([agent], {"monitoring"}, "baseline", result)
    assert result.problems == []


def test_added_capabilities_beyond_baseline_are_reported():
    proxy = deployment("ztunnel", "istio-system", {}, {"containers": [{"name": "proxy", "securityContext": {"capabilities": {"add": ["NET_ADMIN", "CHOWN"]}}}]})
    result = findings()
    check_pods_respect_pod_security([proxy], set(), "baseline", result)
    assert "NET_ADMIN" in result.problems[0]
    assert "CHOWN" not in result.problems[0]


def test_a_resource_without_namespace_is_reported_but_helm_tests_are_ignored():
    resources = [{"kind": "ConfigMap", "metadata": {"name": "nats-config"}},
                 {"kind": "Pod", "metadata": {"name": "nats-test", "annotations": {"helm.sh/hook": "test"}}}]
    result = findings()
    check_every_namespaced_resource_names_its_namespace(resources, result)
    assert len(result.problems) == 1
    assert "nats-config" in result.problems[0]


def test_a_namespace_nobody_creates_is_reported():
    result = findings()
    check_every_namespace_exists([deployment("certgen", "envoy-gateway-system", {})], {"pricing"}, result)
    assert result.problems == ["[test] namespace envoy-gateway-system is used by 1 resources but never created"]


def test_a_namespace_created_by_its_application_is_accepted():
    result = findings()
    check_every_namespace_exists([deployment("certgen", "envoy-gateway-system", {})], {"envoy-gateway-system"}, result)
    assert result.problems == []


def test_a_migration_left_as_a_helm_pre_install_hook_is_reported():
    migration = {"kind": "Job", "metadata": {"name": "instruments-api-migrate-database", "namespace": "pricing", "annotations": {"helm.sh/hook": "pre-install,pre-upgrade"}}}
    result = findings()
    check_database_migrations_wait_for_their_database([migration], result)
    assert len(result.problems) == 1


def test_a_migration_running_as_an_argo_cd_sync_hook_is_accepted():
    migration = {"kind": "Job", "metadata": {"name": "instruments-api-migrate-database", "namespace": "pricing", "annotations": {"argocd.argoproj.io/hook": "Sync"}}}
    result = findings()
    check_database_migrations_wait_for_their_database([migration], result)
    assert result.problems == []


def test_a_migration_named_after_its_image_in_wave_one_is_accepted():
    migration = {"kind": "Job", "metadata": {"name": "instruments-api-migrate-database-0a1b2c3d4e", "namespace": "pricing", "annotations": {"argocd.argoproj.io/sync-wave": "1"}}}
    result = findings()
    check_database_migrations_wait_for_their_database([migration], result)
    assert result.problems == []


def test_a_migration_in_the_first_wave_is_reported():
    migration = {"kind": "Job", "metadata": {"name": "instruments-api-migrate-database-0a1b2c3d4e", "namespace": "pricing", "annotations": {"argocd.argoproj.io/sync-wave": "0"}}}
    result = findings()
    check_database_migrations_wait_for_their_database([migration], result)
    assert len(result.problems) == 1


def test_a_migration_keeping_a_helm_hook_in_wave_one_is_reported():
    migration = {"kind": "Job", "metadata": {"name": "instruments-api-migrate-database", "namespace": "pricing", "annotations": {"argocd.argoproj.io/sync-wave": "1", "helm.sh/hook": "pre-upgrade"}}}
    result = findings()
    check_database_migrations_wait_for_their_database([migration], result)
    assert len(result.problems) == 1
