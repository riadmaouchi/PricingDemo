import json
import subprocess
import sys

import pytest

from openvex import OPENVEX_CONTEXT, document, image_purl, stale_assessments, findings_of, validated

DIGEST = "sha256:" + "d" * 64
REFERENCE = f"registry.localtest.me:5001/pricing/gateway:c-123@{DIGEST}"


def vulnerability(identifier: str, package: str, fixed: str = "", severity: str = "MEDIUM") -> dict:
    return {
        "VulnerabilityID": identifier,
        "PkgName": package,
        "InstalledVersion": "1.0",
        "FixedVersion": fixed,
        "Severity": severity,
        "PkgIdentifier": {"PURL": f"pkg:deb/ubuntu/{package}@1.0"},
    }


def report(*vulnerabilities: dict) -> dict:
    return {"Results": [{"Target": "image", "Vulnerabilities": list(vulnerabilities)}, {"Target": "app.deps.json"}]}


NOT_AFFECTED = {
    "vulnerability": "CVE-2026-1",
    "package": "libsqlite3",
    "images": ["gateway"],
    "status": "not_affected",
    "justification": "vulnerable_code_not_in_execute_path",
    "impactStatement": "The service never opens an SQLite database.",
}


def test_an_image_is_named_by_its_digest_and_repository_without_its_tag():
    assert image_purl(REFERENCE) == "pkg:oci/gateway@sha256%3A" + "d" * 64 + "?repository_url=registry.localtest.me%3A5001/pricing/gateway"


def test_a_fixable_finding_is_affected_with_its_update_and_an_unfixed_one_is_under_investigation():
    vex = document("gateway", REFERENCE, report(vulnerability("CVE-2026-2", "openssl", fixed="3.0.2"), vulnerability("CVE-2026-3", "zlib")), [], "2026-12-02T10:00:00Z")

    assert vex["@context"] == OPENVEX_CONTEXT
    fixable, unfixed = vex["statements"]
    assert (fixable["vulnerability"]["name"], fixable["status"]) == ("CVE-2026-2", "affected")
    assert "3.0.2" in fixable["action_statement"]
    assert fixable["products"] == [{"@id": image_purl(REFERENCE), "subcomponents": [{"@id": "pkg:deb/ubuntu/openssl@1.0"}]}]
    assert unfixed["status"] == "under_investigation"
    assert "action_statement" not in unfixed
    assert all(entry["timestamp"] == "2026-12-02T10:00:00Z" for entry in vex["statements"])


def test_a_written_assessment_decides_the_status_of_its_finding_only_for_the_images_it_names():
    findings = report(vulnerability("CVE-2026-1", "libsqlite3"))

    gateway = document("gateway", REFERENCE, findings, [NOT_AFFECTED], "t")["statements"][0]
    silo = document("silo", REFERENCE.replace("gateway", "silo"), findings, [NOT_AFFECTED], "t")["statements"][0]

    assert (gateway["status"], gateway["justification"], gateway["impact_statement"]) == ("not_affected", "vulnerable_code_not_in_execute_path", "The service never opens an SQLite database.")
    assert silo["status"] == "under_investigation"


def test_the_same_inputs_give_the_same_document_and_a_finding_reported_twice_is_stated_once():
    findings = report(vulnerability("CVE-2026-3", "zlib"), vulnerability("CVE-2026-3", "zlib"))

    first = document("gateway", REFERENCE, findings, [], "t")

    assert first == document("gateway", REFERENCE, findings, [], "t")
    assert len(first["statements"]) == 1
    assert len(findings_of({"Results": None})) == 0


@pytest.mark.parametrize(
    "assessment",
    [
        {**NOT_AFFECTED, "justification": "we checked"},
        {**NOT_AFFECTED, "impactStatement": ""},
        {**NOT_AFFECTED, "status": "affected"},
        {**NOT_AFFECTED, "status": "fixed"},
        {**NOT_AFFECTED, "images": []},
    ],
)
def test_an_assessment_without_its_reasons_is_refused(assessment):
    with pytest.raises(ValueError):
        validated([assessment])


def test_an_assessment_no_finding_matches_any_more_is_stale():
    assert stale_assessments([NOT_AFFECTED], {"gateway": findings_of(report(vulnerability("CVE-2026-1", "libsqlite3")))}) == []
    assert stale_assessments([NOT_AFFECTED], {"gateway": findings_of(report())}) == ["CVE-2026-1 in libsqlite3 of gateway"]
    assert stale_assessments([NOT_AFFECTED], {"silo": []}) == []


def test_the_command_writes_one_document_per_image_and_fails_on_a_stale_assessment(tmp_path):
    gateway_report = tmp_path / "gateway.json"
    gateway_report.write_text(json.dumps(report(vulnerability("CVE-2026-3", "zlib"))))
    images = json.dumps([{"name": "gateway", "reference": REFERENCE, "report": str(gateway_report)}])
    empty = tmp_path / "empty.json"
    empty.write_text(json.dumps({"assessments": []}))
    stale = tmp_path / "stale.json"
    stale.write_text(json.dumps({"assessments": [NOT_AFFECTED]}))

    written = subprocess.run([sys.executable, "openvex.py", images, str(empty), str(tmp_path / "vex"), "--timestamp", "t"], capture_output=True, text=True)
    refused = subprocess.run([sys.executable, "openvex.py", images, str(stale), str(tmp_path / "refused"), "--timestamp", "t"], capture_output=True, text=True)

    assert written.returncode == 0
    assert json.loads((tmp_path / "vex" / "gateway.openvex.json").read_text())["statements"][0]["vulnerability"]["name"] == "CVE-2026-3"
    assert refused.returncode == 1
    assert "CVE-2026-1 in libsqlite3 of gateway" in refused.stderr
    assert not (tmp_path / "refused").exists()
