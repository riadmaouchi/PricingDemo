import { dag } from "@dagger.io/dagger";
import { nodeImage } from "./imageVersions.js";
import type { Pipeline } from "./pipeline.js";
import { ciModuleWorkspace, engWorkspace } from "./pipelineTools.js";
import { scannedWithFindings } from "./scanners.js";

const rustImage = "rust:1.100.1-slim-trixie@sha256:bdf548b9314415469f081d13981d641e7720fb716ca288af2006993cdf8fd819";
const gitleaksImage = "zricethezav/gitleaks:v8.30.1";
const shellcheckImage = "koalaman/shellcheck:v0.11.0@sha256:61862eba1fcf09a484ebcc6feea46f1782532571a34ed51fedf90dd25f925a8d";
const actionlintImage = "rhysd/actionlint:1.7.12@sha256:b1934ee5f1c509618f2508e6eb47ee0d3520686341fec936f3b79331f9315667";
const zizmorImage = "ghcr.io/zizmorcore/zizmor:1.33.1@sha256:ecd3ffe6158de1322e05a044ed43749bee12b1dccb7e1a7859bc6ac4b2a1c516";
const semgrepImage = "semgrep/semgrep:1.189.0";

export function secretScan(pipeline: Pipeline): Promise<string> {
  const scanner = dag.container().from(gitleaksImage).withDirectory("/workspace", pipeline.source);
  return scannedWithFindings(
    "gitleaks",
    scanner,
    ["gitleaks", "dir", "/workspace", "--redact", "--no-banner", "--exit-code", "1", "--report-format", "sarif", "--report-path", "/gitleaks.sarif"],
    "/gitleaks.sarif",
  );
}

export function staticAnalysis(pipeline: Pipeline): Promise<string> {
  const scanner = dag.container().from(semgrepImage).withDirectory("/src", pipeline.source).withWorkdir("/src");
  return scannedWithFindings(
    "semgrep",
    scanner,
    ["semgrep", "scan", "--config", "p/csharp", "--config", "p/typescript", "--config", "p/kubernetes", "--config", "p/secrets", "--error", "--metrics", "off", "--sarif-output=/semgrep.sarif"],
    "/semgrep.sarif",
  );
}

export function workflowSyntax(pipeline: Pipeline): Promise<string> {
  return dag
    .container()
    .from(actionlintImage)
    .withDirectory("/workspace/.github", pipeline.source.directory(".github"))
    .withDirectory("/workspace/.git", dag.directory())
    .withWorkdir("/workspace")
    .withExec(["actionlint", "-color"])
    .stdout();
}

export function workflowSecurity(pipeline: Pipeline): Promise<string> {
  return dag
    .container()
    .from(zizmorImage)
    .withDirectory("/workspace/.github", pipeline.source.directory(".github"))
    .withWorkdir("/workspace")
    .withExec(["zizmor", "--offline", "--min-severity=medium", "--format=plain", ".github"])
    .stdout();
}

export function desktopShell(pipeline: Pipeline): Promise<string> {
  return dag
    .container()
    .from(rustImage)
    .withMountedCache("/var/cache/apt", dag.cacheVolume("desktop-apt-cache"))
    .withExec([
      "sh",
      "-c",
      "apt-get update && apt-get install -y --no-install-recommends pkg-config libwebkit2gtk-4.1-dev libgtk-3-dev libayatana-appindicator3-dev librsvg2-dev libsoup-3.0-dev",
    ])
    .withMountedCache("/usr/local/cargo/registry", dag.cacheVolume("desktop-cargo-registry"))
    .withMountedCache("/desktop/target", dag.cacheVolume("desktop-cargo-target"))
    .withDirectory("/desktop", pipeline.source.directory("desktop"))
    .withWorkdir("/desktop")
    .withExec(["rustup", "component", "add", "rustfmt", "clippy"])
    .withExec(["cargo", "fmt", "--check"])
    .withExec(["cargo", "clippy", "--all-targets", "--locked", "--", "-D", "warnings"])
    .withExec(["cargo", "test", "--locked"])
    .stdout();
}

export function engToolTests(pipeline: Pipeline): Promise<string> {
  return engWorkspace(pipeline)
    .withExec(["sh", "-c", "node --test eng/test/*.test.ts"])
    .withExec(["node", "eng/openVexCommand.ts", "--validate"])
    .stdout();
}

export function workstationToolingScript(pipeline: Pipeline): Promise<string> {
  return dag
    .container()
    .from(shellcheckImage)
    .withFile("/eng/workstation-tooling.sh", pipeline.source.file("eng/workstation-tooling.sh"))
    .withExec(["shellcheck", "--severity=warning", "--shell=bash", "/eng/workstation-tooling.sh"])
    .stdout();
}

export function lineEndings(pipeline: Pipeline): Promise<string> {
  return dag
    .container()
    .from(nodeImage)
    .withDirectory("/workspace", pipeline.source)
    .withFile("/checker/src/lineEndings.ts", pipeline.source.file("ci/src/lineEndings.ts"))
    .withFile("/checker/cli/lineEndings.ts", pipeline.source.file("ci/cli/lineEndings.ts"))
    .withExec(["node", "/checker/cli/lineEndings.ts"])
    .stdout();
}

export function ciModuleTests(pipeline: Pipeline): Promise<string> {
  return ciModuleWorkspace(pipeline).withExec(["sh", "-c", "node --test test/*.test.ts"]).stdout();
}
