import { type Container, dag, type Directory } from "@dagger.io/dagger";
import { nodeImage } from "./imageVersions.js";
import type { Pipeline } from "./pipeline.js";

export function engWithDependencies(pipeline: Pipeline): Directory {
  return dag
    .container()
    .from(nodeImage)
    .withDirectory("/eng", pipeline.source.directory("eng"), { include: ["*.ts", "test/**", "package.json", "package-lock.json", ".npmrc"] })
    .withWorkdir("/eng")
    .withExec(["npm", "ci", "--ignore-scripts", "--engine-strict", "--no-audit"])
    .withExec(["npm", "audit", "signatures"])
    .directory("/eng");
}

const brandAssetCopies = [
  "web/public/*",
  "web/packages/desk-kit/src/shell/brand-mark.svg",
  "site/public/*",
  "site/src/assets/logo-*.svg",
];

export function engWorkspace(pipeline: Pipeline): Container {
  return dag
    .container()
    .from(nodeImage)
    .withDirectory("/workspace/eng", engWithDependencies(pipeline))
    .withDirectory("/workspace/deploy", pipeline.source.directory("deploy"))
    .withFile("/workspace/docs/azure-setup.md", pipeline.source.file("docs/azure-setup.md"))
    .withFile("/workspace/docs/alerts.md", pipeline.source.file("docs/alerts.md"))
    .withFile("/workspace/docs/dashboards.md", pipeline.source.file("docs/dashboards.md"))
    .withDirectory("/workspace/docs/images", pipeline.source.directory("docs/images"))
    .withFile("/workspace/src/Gateway/Gateway/appsettings.json", pipeline.source.file("src/Gateway/Gateway/appsettings.json"))
    .withDirectory("/workspace/src/TokenLedger/TokenLedger.Adapters/Network", pipeline.source.directory("src/TokenLedger/TokenLedger.Adapters/Network"))
    .withDirectory("/workspace/branding", pipeline.source.directory("branding"))
    .withDirectory("/workspace/api", pipeline.source.directory("api"))
    .withDirectory("/workspace/web/packages/desk-kit/src/wire", pipeline.source.directory("web/packages/desk-kit/src/wire"))
    .withDirectory("/workspace", pipeline.source, { include: brandAssetCopies })
    .withWorkdir("/workspace");
}

export function ciModuleWorkspace(pipeline: Pipeline): Container {
  return dag
    .container()
    .from(nodeImage)
    .withDirectory("/workspace/ci", pipeline.source.directory("ci"), { include: ["src", "plan", "budget", "test", "mutation-targets.json", "stage-budget.json"] })
    .withFile("/workspace/tests/Concurrency.Tests/rewrite.coyote.json", pipeline.source.file("tests/Concurrency.Tests/rewrite.coyote.json"))
    .withFile("/workspace/api/messages.json", pipeline.source.file("api/messages.json"))
    .withDirectory("/workspace/.github/workflows", pipeline.source.directory(".github/workflows"))
    .withDirectory("/workspace/.github/actions", pipeline.source.directory(".github/actions"))
    .withFile("/workspace/deploy/helmfile.yaml.gotmpl", pipeline.source.file("deploy/helmfile.yaml.gotmpl"))
    .withFile("/workspace/renovate.json", pipeline.source.file("renovate.json"))
    .withFile("/workspace/deploy/helm/azure-foundations/values.yaml", pipeline.source.file("deploy/helm/azure-foundations/values.yaml"))
    .withFile("/workspace/deploy/helm/pricing-platform/values.yaml", pipeline.source.file("deploy/helm/pricing-platform/values.yaml"))
    .withWorkdir("/workspace/ci");
}
