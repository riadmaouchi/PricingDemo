import { join } from "node:path";
import { run, stateDirectory } from "./externalCommands.ts";
import { clusterApiUpgradeCommands } from "./workstationTasks.ts";

for (const command of clusterApiUpgradeCommands(process.env.usage_apply === "true")) {
  run(command.tool, command.args, { env: { KUBECONFIG: join(stateDirectory, "pricing.kubeconfig") } });
}
