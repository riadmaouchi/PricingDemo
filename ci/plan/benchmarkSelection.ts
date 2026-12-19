export interface BenchmarkClass {
  name: string;
  namespaces: readonly string[];
}

const usedNamespace = /^[ \t]*using[ \t]+(?:static[ \t]+)?([A-Za-z_][\w.]*)[ \t]*;/gm;

export function benchmarkClassOf(fileName: string, source: string): BenchmarkClass {
  return { name: fileName.replace(/\.cs$/, ""), namespaces: [...source.matchAll(usedNamespace)].map((match) => match[1] ?? "") };
}

const covers = (benchmark: BenchmarkClass, project: string) =>
  benchmark.namespaces.some((namespace) => namespace === project || namespace.startsWith(`${project}.`));

const sourceProjectOf = (path: string) => {
  const parts = path.split("/");
  return parts.length >= 4 && parts[0] === "src" && path.endsWith(".cs") ? parts[2] : undefined;
};

export function benchmarksCoveringChanges(changedFiles: readonly string[], benchmarks: readonly BenchmarkClass[]): string[] {
  const changedBenchmarks = changedFiles.filter((path) => path.startsWith("benchmarks/") && path.endsWith("Benchmarks.cs")).map((path) => path.split("/").pop()?.replace(/\.cs$/, "") ?? "");
  const changedProjects = [...new Set(changedFiles.flatMap((path) => sourceProjectOf(path) ?? []))];
  const covering = benchmarks.filter((benchmark) => changedProjects.some((project) => covers(benchmark, project))).map((benchmark) => benchmark.name);
  return [...new Set([...covering, ...changedBenchmarks.filter((name) => benchmarks.some((benchmark) => benchmark.name === name))])].sort((left, right) => left.localeCompare(right));
}
