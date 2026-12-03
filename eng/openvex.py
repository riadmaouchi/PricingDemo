import argparse
import hashlib
import json
import pathlib
import sys
from urllib.parse import quote

OPENVEX_CONTEXT = "https://openvex.dev/ns/v0.2.0"
AUTHOR = "Pricing platform CI"
NOT_AFFECTED_JUSTIFICATIONS = {
    "component_not_present",
    "vulnerable_code_not_present",
    "vulnerable_code_not_in_execute_path",
    "vulnerable_code_cannot_be_controlled_by_adversary",
    "inline_mitigations_already_exist",
}


class StaleAssessment(Exception):
    pass


def image_purl(reference: str) -> str:
    repository, _, digest = reference.partition("@")
    path, _, last = repository.rpartition("/")
    name = last.split(":")[0]
    repository_url = f"{path}/{name}" if path else name
    return f"pkg:oci/{name}@{quote(digest, safe='')}?repository_url={quote(repository_url, safe='/')}"


def findings_of(trivy_report: dict) -> list[dict]:
    findings = {}
    for result in trivy_report.get("Results") or []:
        for vulnerability in result.get("Vulnerabilities") or []:
            package = vulnerability.get("PkgIdentifier", {}).get("PURL") or f"pkg:generic/{vulnerability['PkgName']}@{vulnerability.get('InstalledVersion', '')}"
            key = (vulnerability["VulnerabilityID"], package)
            findings[key] = {
                "vulnerability": vulnerability["VulnerabilityID"],
                "package": package,
                "packageName": vulnerability["PkgName"],
                "fixedVersion": vulnerability.get("FixedVersion", ""),
                "severity": vulnerability.get("Severity", "UNKNOWN"),
            }
    return [findings[key] for key in sorted(findings)]


def assessment_of(assessments: list[dict], image: str, finding: dict) -> dict | None:
    for assessment in assessments:
        if assessment["vulnerability"] == finding["vulnerability"] and assessment["package"] == finding["packageName"] and image in assessment["images"]:
            return assessment
    return None


def validated(assessments: list[dict]) -> list[dict]:
    for assessment in assessments:
        status = assessment.get("status")
        if status == "not_affected":
            if assessment.get("justification") not in NOT_AFFECTED_JUSTIFICATIONS or not assessment.get("impactStatement"):
                raise ValueError(f"{assessment['vulnerability']}: not_affected needs a justification among {sorted(NOT_AFFECTED_JUSTIFICATIONS)} and an impact statement")
        elif status == "affected":
            if not assessment.get("actionStatement"):
                raise ValueError(f"{assessment['vulnerability']}: affected needs an action statement")
        else:
            raise ValueError(f"{assessment['vulnerability']}: an assessment is either not_affected or affected, not {status}")
        if not assessment.get("images"):
            raise ValueError(f"{assessment['vulnerability']}: an assessment names the images it covers")
    return assessments


def statement(finding: dict, product: str, assessment: dict | None) -> dict:
    entry = {
        "vulnerability": {"name": finding["vulnerability"]},
        "products": [{"@id": product, "subcomponents": [{"@id": finding["package"]}]}],
    }
    if assessment is not None:
        entry["status"] = assessment["status"]
        if assessment["status"] == "not_affected":
            entry["justification"] = assessment["justification"]
            entry["impact_statement"] = assessment["impactStatement"]
        else:
            entry["action_statement"] = assessment["actionStatement"]
    elif finding["fixedVersion"]:
        entry["status"] = "affected"
        entry["action_statement"] = f"Update {finding['packageName']} to {finding['fixedVersion']}: the image is rebuilt on its next delivery."
    else:
        entry["status"] = "under_investigation"
    return entry


def document(image: str, reference: str, trivy_report: dict, assessments: list[dict], timestamp: str) -> dict:
    product = image_purl(reference)
    findings = findings_of(trivy_report)
    statements = [statement(finding, product, assessment_of(assessments, image, finding)) for finding in findings]
    for entry in statements:
        entry["timestamp"] = timestamp
    identity = hashlib.sha256(json.dumps([product, statements], sort_keys=True).encode()).hexdigest()
    return {
        "@context": OPENVEX_CONTEXT,
        "@id": f"https://openvex.dev/docs/pricing-platform/{identity}",
        "author": AUTHOR,
        "timestamp": timestamp,
        "version": 1,
        "statements": statements,
    }


def stale_assessments(assessments: list[dict], findings_by_image: dict[str, list[dict]]) -> list[str]:
    stale = []
    for assessment in assessments:
        for image in assessment["images"]:
            if image in findings_by_image and not any(
                finding["vulnerability"] == assessment["vulnerability"] and finding["packageName"] == assessment["package"]
                for finding in findings_by_image[image]
            ):
                stale.append(f"{assessment['vulnerability']} in {assessment['package']} of {image}")
    return stale


def main() -> int:
    parser = argparse.ArgumentParser(description="Write one OpenVEX document per published image from its Trivy report and the assessments kept in the repository")
    parser.add_argument("images", help="JSON array of {name, reference, report} where report is the path of a Trivy JSON report")
    parser.add_argument("assessments", help="Path of deploy/vex/assessments.json")
    parser.add_argument("output_directory")
    parser.add_argument("--timestamp", required=True)
    arguments = parser.parse_args()

    assessments = validated(json.loads(pathlib.Path(arguments.assessments).read_text())["assessments"])
    images = json.loads(arguments.images)
    reports = {image["name"]: json.loads(pathlib.Path(image["report"]).read_text()) for image in images}
    stale = stale_assessments(assessments, {name: findings_of(report) for name, report in reports.items()})
    if stale:
        print("Assessments no longer matching any finding, remove them: " + "; ".join(stale), file=sys.stderr)
        return 1

    output = pathlib.Path(arguments.output_directory)
    output.mkdir(parents=True, exist_ok=True)
    for image in images:
        vex = document(image["name"], image["reference"], reports[image["name"]], assessments, arguments.timestamp)
        (output / f"{image['name']}.openvex.json").write_text(json.dumps(vex, indent=2) + "\n")
    return 0


if __name__ == "__main__":
    sys.exit(main())
