import { existsSync, mkdirSync, symlinkSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { deliveredCommitOf, deliveryCheckoutOf, referenceListArguments, referencesOf, worktreeAddArguments, worktreeRemoveArguments } from "./deliveryCheckout.ts";
import { announce, linesOf, output, quietly, repositoryRoot, run } from "./externalCommands.ts";

const inTheRepository = { cwd: repositoryRoot };
const references = referencesOf(output("git", referenceListArguments, inTheRepository), output("git", ["rev-parse", "HEAD"], inTheRepository));
const commit = deliveredCommitOf(process.argv[2], references, linesOf(output("git", ["rev-list", "--all"], inTheRepository)));
const checkout = deliveryCheckoutOf(repositoryRoot, tmpdir(), commit);
announce(`Delivering commit ${commit.slice(0, 12)} from its own checkout ${checkout.directory}: this working tree stays free`);
mkdirSync(dirname(checkout.directory), { recursive: true });
if (existsSync(checkout.directory)) {
  quietly("git", worktreeRemoveArguments(checkout), inTheRepository);
}
quietly("git", worktreeAddArguments(checkout), inTheRepository);
try {
  symlinkSync(checkout.linkedState.target, checkout.linkedState.link, "dir");
  run("npm", ["ci", "--prefix", "eng", "--ignore-scripts", "--engine-strict", "--no-audit", "--silent"], { cwd: checkout.directory });
  run("node", [join("eng", "createWorkstationPlatformCommand.ts")], { cwd: checkout.directory });
} finally {
  quietly("git", worktreeRemoveArguments(checkout), inTheRepository);
}
