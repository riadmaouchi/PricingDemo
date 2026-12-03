import argparse
import json
import pathlib
import sys

BUILD_TYPE = "https://github.com/pricing/pricing-platform/ci/publish-signed-images@v1"
BUILDER_ID = "https://github.com/pricing/pricing-platform/ci@v1"


def resolved_dependencies(source_digest: str, base_image: str, base_digest: str) -> list[dict]:
    dependencies = [{"uri": "pricing-platform-source", "digest": {"sha256": source_digest.removeprefix("sha256:")}}]
    if base_image:
        base = {"uri": f"oci://{base_image}"}
        if base_digest:
            base["digest"] = {"sha256": base_digest.removeprefix("sha256:")}
        dependencies.append(base)
    return dependencies


def provenance_predicate(image: dict, registry: str, tag: str, source_digest: str, invocation_id: str, started_on: str, finished_on: str) -> dict:
    return {
        "buildDefinition": {
            "buildType": BUILD_TYPE,
            "externalParameters": {"registry": registry, "image": image["name"], "tag": tag},
            "internalParameters": {"daggerFunction": "publish-signed-images"},
            "resolvedDependencies": resolved_dependencies(source_digest, image.get("baseImage", ""), image.get("baseDigest", "")),
        },
        "runDetails": {
            "builder": {"id": BUILDER_ID},
            "metadata": {"invocationId": invocation_id, "startedOn": started_on, "finishedOn": finished_on},
        },
    }


def main() -> int:
    parser = argparse.ArgumentParser(description="Write one SLSA v1 provenance predicate per published image")
    parser.add_argument("images", help="JSON array of {name, baseImage, baseDigest}")
    parser.add_argument("output_directory")
    parser.add_argument("--registry", required=True)
    parser.add_argument("--tag", required=True)
    parser.add_argument("--source-digest", required=True)
    parser.add_argument("--invocation-id", required=True)
    parser.add_argument("--started-on", required=True)
    parser.add_argument("--finished-on", required=True)
    arguments = parser.parse_args()
    output = pathlib.Path(arguments.output_directory)
    output.mkdir(parents=True, exist_ok=True)
    images = json.loads(arguments.images)
    for image in images:
        predicate = provenance_predicate(
            image, arguments.registry, arguments.tag, arguments.source_digest, arguments.invocation_id, arguments.started_on, arguments.finished_on)
        (output / f"{image['name']}.provenance.json").write_text(json.dumps(predicate, indent=2) + "\n")
    print(f"wrote {len(images)} provenance predicates", file=sys.stderr)
    return 0


if __name__ == "__main__":
    sys.exit(main())
