import { existsSync, mkdirSync, symlinkSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { deliveredReferenceOf, deliveryCheckoutOf, worktreeAddArguments, worktreeRemoveArguments } from "./deliveryCheckout.ts";
import { announce, output, quietly, repositoryRoot, run } from "./externalCommands.ts";

const reference = deliveredReferenceOf(process.argv[2]);
const commit = output("git", ["-C", repositoryRoot, "rev-parse", "--verify", "--end-of-options", `${reference}^{commit}`]).trim();
const checkout = deliveryCheckoutOf(repositoryRoot, tmpdir(), commit);
announce(`Delivering commit ${commit.slice(0, 12)} from its own checkout ${checkout.directory}: this working tree stays free`);
mkdirSync(dirname(checkout.directory), { recursive: true });
if (existsSync(checkout.directory)) {
  quietly("git", worktreeRemoveArguments(repositoryRoot, checkout));
}
quietly("git", worktreeAddArguments(repositoryRoot, checkout));
try {
  symlinkSync(checkout.linkedState.target, checkout.linkedState.link, "dir");
  run("npm", ["ci", "--prefix", "eng", "--ignore-scripts", "--engine-strict", "--no-audit", "--silent"], { cwd: checkout.directory });
  run("node", [join("eng", "createWorkstationPlatformCommand.ts")], { cwd: checkout.directory });
} finally {
  quietly("git", worktreeRemoveArguments(repositoryRoot, checkout));
}
