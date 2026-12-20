import { chmodSync, mkdirSync, writeFileSync } from "node:fs";
import { dirname, resolve } from "node:path";
import { output, repositoryRoot } from "./externalCommands.ts";
import { hookScriptOf } from "./prePush.ts";

const hook = resolve(repositoryRoot, output("git", ["rev-parse", "--git-path", "hooks/pre-push"], { cwd: repositoryRoot }));
mkdirSync(dirname(hook), { recursive: true });
writeFileSync(hook, hookScriptOf(resolve(repositoryRoot, "eng", "prePushCommand.ts")));
chmodSync(hook, 0o755);
console.log(`pre-push hook installed in ${hook}`);
