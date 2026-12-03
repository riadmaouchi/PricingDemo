import json
import subprocess
import sys

from slsa_provenance import BUILDER_ID, provenance_predicate

GATEWAY = {"name": "gateway", "baseImage": "mcr.microsoft.com/dotnet/aspnet:11.0-resolute-chiseled-composite", "baseDigest": "sha256:" + "a" * 64}


def test_the_predicate_names_the_builder_the_parameters_and_the_run():
    predicate = provenance_predicate(GATEWAY, "ghcr.io/pricing", "1.4.0", "sha256:" + "b" * 64, "run-42", "2026-11-29T10:00:00Z", "2026-11-29T10:20:00Z")

    assert predicate["runDetails"]["builder"]["id"] == BUILDER_ID
    assert predicate["buildDefinition"]["externalParameters"] == {"registry": "ghcr.io/pricing", "image": "gateway", "tag": "1.4.0"}
    assert predicate["runDetails"]["metadata"] == {"invocationId": "run-42", "startedOn": "2026-11-29T10:00:00Z", "finishedOn": "2026-11-29T10:20:00Z"}


def test_the_source_and_the_base_image_are_resolved_dependencies_with_bare_digests():
    predicate = provenance_predicate(GATEWAY, "ghcr.io/pricing", "1.4.0", "sha256:" + "b" * 64, "run-42", "s", "f")

    assert predicate["buildDefinition"]["resolvedDependencies"] == [
        {"uri": "pricing-platform-source", "digest": {"sha256": "b" * 64}},
        {"uri": "oci://mcr.microsoft.com/dotnet/aspnet:11.0-resolute-chiseled-composite", "digest": {"sha256": "a" * 64}},
    ]


def test_an_image_without_a_recorded_base_digest_still_names_its_base():
    desk = {"name": "web", "baseImage": "nginxinc/nginx-unprivileged:alpine-slim", "baseDigest": ""}

    dependencies = provenance_predicate(desk, "r", "t", "sha256:" + "c" * 64, "i", "s", "f")["buildDefinition"]["resolvedDependencies"]

    assert dependencies[1] == {"uri": "oci://nginxinc/nginx-unprivileged:alpine-slim"}


def test_an_image_without_a_known_base_lists_the_source_only():
    dependencies = provenance_predicate({"name": "x"}, "r", "t", "c" * 64, "i", "s", "f")["buildDefinition"]["resolvedDependencies"]

    assert dependencies == [{"uri": "pricing-platform-source", "digest": {"sha256": "c" * 64}}]


def test_one_predicate_file_is_written_per_image(tmp_path):
    images = json.dumps([GATEWAY, {"name": "web", "baseImage": "", "baseDigest": ""}])

    subprocess.run(
        [sys.executable, "slsa_provenance.py", images, str(tmp_path), "--registry", "r", "--tag", "t", "--source-digest", "d" * 64,
         "--invocation-id", "i", "--started-on", "s", "--finished-on", "f"],
        check=True, capture_output=True)

    assert sorted(path.name for path in tmp_path.iterdir()) == ["gateway.provenance.json", "web.provenance.json"]
    assert json.loads((tmp_path / "web.provenance.json").read_text())["buildDefinition"]["externalParameters"]["image"] == "web"
