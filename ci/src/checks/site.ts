import { type Container, dag } from "@dagger.io/dagger";
import { nodeImage } from "./imageVersions.js";
import type { Pipeline } from "./pipeline.js";

export function projectSite(pipeline: Pipeline): Promise<string> {
  return siteWorkspace(pipeline)
    .withExec(["node", "../ci/cli/projectSite.ts", "/no-reports", ".", "local", "riadmaouchi/PricingDemo", "/PricingDemo/"])
    .withExec(["npx", "astro", "build"])
    .withExec(["sh", "-c", "test -f dist/index.html && test -f dist/rules/index.html && grep -q data-picture-theme dist/components/index.html && test -f dist/decisions/index.html && test -f dist/guides/architecture/index.html && test -f dist/images/dashboards/service-objectives.png && test -f dist/apis/instruments/index.html && test -f dist/badges/rules.json && grep -q 'class=\"trend' dist/quality/index.html"])
    .stdout();
}

export function siteWorkspace(pipeline: Pipeline): Container {
  return dag
    .container()
    .from(nodeImage)
    .withMountedCache("/root/.npm", dag.cacheVolume("npm-cache"))
    .withDirectory("/workspace/site", pipeline.source.directory("site"), {
      exclude: ["node_modules", "dist", ".astro", "src/data", "src/content/docs/guides", "src/content/docs/decisions", "public/badges", "public/images", "public/history"],
    })
    .withDirectory("/workspace/ci", pipeline.source.directory("ci"), { include: ["src", "cli", "mutation-targets.json", "stage-budget.json"] })
    .withDirectory("/workspace/docs", pipeline.source.directory("docs"))
    .withDirectory("/workspace/web/stories-visual/references", pipeline.source.directory("web/stories-visual/references"))
    .withDirectory("/workspace/api", pipeline.source.directory("api"))
    .withFile("/workspace/benchmarks/allocation-budget.json", pipeline.source.file("benchmarks/allocation-budget.json"))
    .withWorkdir("/workspace/site")
    .withExec(["npm", "ci", "--ignore-scripts", "--engine-strict"]);
}
