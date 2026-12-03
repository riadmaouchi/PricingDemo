# 0017 — VEX states what we know of each vulnerability; it never silences a scan

**Context.** Every published image is signed with its CycloneDX SBOM and its SLSA provenance. A consumer of an image (Kyverno, an auditor, another team) still has to guess, for each CVE a scanner reports in it, whether we know about it and what we do about it. VEX (Vulnerability Exploitability eXchange) answers that question; Trivy can also read VEX to hide findings, which is exactly what the platform rule "no scanner exceptions" forbids.

**Decision.**
- `publish-signed-images` scans each image with Trivy (JSON, every severity, unfixed included), writes one OpenVEX 0.2 document per image (`eng/openvex.py`) and attaches it with `cosign attest --type openvex`, next to the SBOM and the provenance. The product is the image by digest (`pkg:oci/<name>@sha256:…?repository_url=…`), each subcomponent the package URL Trivy reports.
- Every finding gets a statement: `affected` with the update to apply when the distribution ships a fix, `under_investigation` when it does not.
- `not_affected` (or an `affected` with our own action) comes only from an assessment written in `deploy/vex/assessments.json`: vulnerability, package, images, a justification from the OpenVEX list and an impact statement. An assessment without its reasons is refused, and one that no current finding matches any more fails the generation, so the file never keeps stale claims.
- The `checks` scan (`scanImages`) never reads VEX: a HIGH or CRITICAL fixed upstream still breaks the build until the image ships the fix. `vexTool` in `checks` runs the generator tests and validates the assessments file.

**Consequences.** Consumers can read the exploitability of every reported vulnerability from the registry (`cosign verify-attestation --type openvex`). The assessments file starts empty: writing a `not_affected` is a reviewed change with its justification, never a way to turn the build green. The profiler image (decision 0018) is published, scanned and attested like every other image.
