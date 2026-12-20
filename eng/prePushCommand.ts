import { readFileSync } from "node:fs";
import { join } from "node:path";
import { outputOrNothing, repositoryRoot, run } from "./externalCommands.ts";
import { comparedFrom, isDeletion, pushedRefsOf, quickChecksOf, refusalOf } from "./prePush.ts";

const refs = pushedRefsOf(readFileSync(0, "utf8"));
const refusal = refusalOf(refs);
if (refusal !== null) {
  console.error(`pre-push: ${refusal}`);
  process.exit(1);
}

const changed = new Set<string>();
for (const ref of refs.filter((pushed) => !isDeletion(pushed))) {
  const base = comparedFrom(ref) ?? outputOrNothing("git", ["merge-base", "origin/main", ref.localSha], { cwd: repositoryRoot });
  const files = outputOrNothing("git", ["diff", "--name-only", "--diff-filter=d", `${base}..${ref.localSha}`], { cwd: repositoryRoot });
  for (const file of files.split("\n").filter(Boolean)) {
    changed.add(file);
  }
}

for (const check of quickChecksOf([...changed])) {
  console.log(`pre-push: ${check.name}`);
  const directory = check.directory === "web" ? join(repositoryRoot, "web") : repositoryRoot;
  const command = check.command.startsWith("web/") ? join(repositoryRoot, check.command) : check.command;
  run(command, check.args, { cwd: directory });
}
