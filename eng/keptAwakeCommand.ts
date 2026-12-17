import { run } from "./externalCommands.ts";
import { keptAwake } from "./workstationTasks.ts";

const [tool, ...args] = process.argv.slice(2);
if (!tool) {
  throw new Error("name the command to keep the machine awake for, for example: node eng/keptAwakeCommand.ts npx playwright test");
}
const command = keptAwake(process.platform, { tool, args });
run(command.tool, command.args);
