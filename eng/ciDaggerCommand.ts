import { run } from "./externalCommands.ts";
import { containerSocket } from "./workstationHostCommands.ts";
import { daggerCallOf, keptAwake, type DaggerTask } from "./workstationTasks.ts";

const task = process.argv[2] as DaggerTask;
const choice = task === "integration-tests" ? process.env.usage_project : process.env.usage_group;
const command = keptAwake(process.platform, { tool: "dagger", args: daggerCallOf(task, choice) });
run(command.tool, command.args, { env: { DOCKER_HOST: `unix://${containerSocket()}` } });
