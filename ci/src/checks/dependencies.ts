import { dag } from "@dagger.io/dagger";
import { prereleasePackagesOf, prereleaseVerdict, stableReleaseOf } from "../prereleasePackages.js";
import { webWorkspace } from "./deskWorkspace.js";
import { dotnetWorkspace } from "./dotnetWorkspace.js";
import type { Pipeline } from "./pipeline.js";
import { siteWorkspace } from "./site.js";

const osvScannerImage = "ghcr.io/google/osv-scanner:v2.7.1";

export async function dependencyAudit(pipeline: Pipeline): Promise<string> {
  const dotnetAudit = dotnetWorkspace(pipeline)
    .withEnvVariable("NuGetAudit", "true")
    .withExec(["dotnet", "restore", "PricingDemo.slnx", "--locked-mode", "-p:ContinuousIntegrationBuild=true"])
    .withExec(["sh", "-c", "dotnet list PricingDemo.slnx package --vulnerable --include-transitive | tee /audit.txt && ! grep -q 'has the following vulnerable packages' /audit.txt"])
    .stdout();
  const webAudit = webWorkspace(pipeline).withExec(["npm", "audit", "signatures"]).withExec(["npm", "audit", "--omit=dev", "--audit-level=moderate"]).withExec(["npm", "audit", "--audit-level=high"]).stdout();
  const lockfileScan = dag
    .container()
    .from(osvScannerImage)
    .withDirectory("/workspace", pipeline.source)
    .withExec(["/osv-scanner", "scan", "source", "--recursive", "/workspace"])
    .stdout();
  const siteAudit = siteWorkspace(pipeline).withExec(["npm", "audit", "signatures"]).withExec(["npm", "audit", "--audit-level=moderate"]).stdout();
  return (await Promise.all([dotnetAudit, webAudit, siteAudit, lockfileScan])).join("\n");
}

export async function prereleasePackages(pipeline: Pipeline): Promise<string> {
  const dependencies = prereleasePackagesOf(await pipeline.source.file("Directory.Packages.props").contents());
  const released = await Promise.all(
    dependencies.map(async (dependency) => {
      const answer = await fetch(`https://api.nuget.org/v3-flatcontainer/${dependency.id.toLowerCase()}/index.json`, {
        headers: { "User-Agent": "pricing-platform-ci" },
      });
      if (!answer.ok) {
        throw new Error(`NuGet answered ${answer.status} for ${dependency.id}.`);
      }
      const { versions } = (await answer.json()) as { versions: string[] };
      return { dependency, stable: stableReleaseOf(dependency, versions) };
    }),
  );
  const verdict = prereleaseVerdict(released);
  if (!verdict.passed) {
    throw new Error(verdict.report);
  }
  return verdict.report;
}
