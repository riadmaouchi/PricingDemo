import { createHash } from "node:crypto";
import { arch } from "node:os";
import { existsSync, readdirSync, readFileSync, statSync } from "node:fs";
import { dirname, join, relative, resolve } from "node:path";

export const sharedBuildInputs = ["Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props", "nuget.config", "global.json"];
const ignoredDirectories = new Set(["bin", "obj", "node_modules", "dist", "coverage", "reports", "test-results", "playwright-report", ".stryker-tmp", "StrykerOutput"]);

export const dotnetImages = [
  { repository: "instruments-api", valuesKey: "instrumentsApi", project: "src/Instruments/Instruments.Api" },
  { repository: "pricing-parameters-api", valuesKey: "pricingParametersApi", project: "src/PricingParameters/PricingParameters.Api" },
  { repository: "positions-api", valuesKey: "positionsApi", project: "src/Positions/Positions.Api" },
  { repository: "request-history-api", valuesKey: "requestHistoryApi", project: "src/RequestHistory/RequestHistory.Api" },
  { repository: "market-history-recorder", valuesKey: "marketHistoryRecorder", project: "src/MarketHistory/MarketHistory.Recorder" },
  { repository: "market-data-feeder", valuesKey: "marketDataFeeder", project: "src/MarketData/MarketData.Feeder" },
  { repository: "pricing-silo", valuesKey: "pricingSilo", project: "src/Pricing/Pricing.Silo" },
  { repository: "trader-agent-api", valuesKey: "traderAgentApi", project: "src/TraderAgent/TraderAgent.Api" },
  { repository: "market-news-api", valuesKey: "marketNewsApi", project: "src/MarketNews/MarketNews.Api" },
  { repository: "token-ledger-api", valuesKey: "tokenLedgerApi", project: "src/TokenLedger/TokenLedger.Api" },
  { repository: "quoting-backtester", valuesKey: "quotingBacktester", project: "src/Quoting/Quoting.Backtester" },
  { repository: "gateway", valuesKey: "gateway", project: "src/Gateway/Gateway" },
];
export const directoryImages = [
  { repository: "web", valuesKey: "web", roots: ["web"] },
  { repository: "keycloak", valuesKey: "keycloak", roots: ["deploy/keycloak/Dockerfile"] },
  { repository: "postgres-market-history", valuesKey: "postgresMarketHistory", roots: ["deploy/postgres-market-history/Dockerfile"] },
  { repository: "dotnet-profiler", valuesKey: "dotnetProfiler", roots: ["deploy/profiling/Dockerfile"] },
];

export interface ImageFingerprint {
  repository: string;
  valuesKey: string;
  tag: string;
}

export function byPathParts(left: string, right: string): number {
  const leftParts = left.split("/");
  const rightParts = right.split("/");
  for (let index = 0; index < Math.min(leftParts.length, rightParts.length); index++) {
    const leftPart = leftParts[index] ?? "";
    const rightPart = rightParts[index] ?? "";
    if (leftPart !== rightPart) {
      return leftPart < rightPart ? -1 : 1;
    }
  }
  return leftParts.length - rightParts.length;
}

export function filesUnder(path: string): string[] {
  if (statSync(path).isFile()) {
    return [path];
  }
  return readdirSync(path, { recursive: true, encoding: "utf8" })
    .filter((entry) => !entry.split("/").some((part) => ignoredDirectories.has(part)) && !entry.endsWith(".DS_Store"))
    .map((entry) => join(path, entry))
    .filter((file) => statSync(file).isFile())
    .sort(byPathParts);
}

export function referencedProjectDirectories(projectDirectory: string, seen = new Set<string>()): Set<string> {
  if (seen.has(projectDirectory)) {
    return seen;
  }
  seen.add(projectDirectory);
  const projectFile = readdirSync(projectDirectory).find((entry) => entry.endsWith(".csproj"));
  if (projectFile === undefined) {
    return seen;
  }
  for (const [, include = ""] of readFileSync(join(projectDirectory, projectFile), "utf8").matchAll(/<ProjectReference\s+Include="([^"]+)"/g)) {
    referencedProjectDirectories(resolve(projectDirectory, dirname(include.replaceAll("\\", "/"))), seen);
  }
  return seen;
}

export function fingerprint(repositoryRoot: string, files: readonly string[], salt: string): string {
  const digest = createHash("sha256").update(salt);
  for (const file of [...new Set(files)].map((path) => relative(repositoryRoot, path)).sort(byPathParts)) {
    digest.update(file).update("\0").update(readFileSync(join(repositoryRoot, file))).update("\0");
  }
  return `c-${digest.digest("hex").slice(0, 16)}`;
}

export function imageFingerprints(repositoryRoot: string, runtimeIdentifier: string): ImageFingerprint[] {
  const root = resolve(repositoryRoot);
  const shared = sharedBuildInputs.map((name) => join(root, name)).filter((path) => existsSync(path));
  return [
    ...dotnetImages.map(({ repository, valuesKey, project }) => {
      const inputs = [...referencedProjectDirectories(join(root, project))].flatMap(filesUnder);
      return { repository, valuesKey, tag: fingerprint(root, [...inputs, ...shared], `dotnet ${runtimeIdentifier}`) };
    }),
    ...directoryImages.map(({ repository, valuesKey, roots }) => ({ repository, valuesKey, tag: fingerprint(root, roots.flatMap((path) => filesUnder(join(root, path))), repository) })),
  ];
}

if (import.meta.main) {
  for (const { repository, valuesKey, tag } of imageFingerprints(resolve(import.meta.dirname, ".."), `linux-${arch() === "arm64" ? "arm64" : "x64"}`)) {
    console.log(repository, valuesKey, tag);
  }
}
