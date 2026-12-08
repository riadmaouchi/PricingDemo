import { execFileSync } from "node:child_process";
import { createHash } from "node:crypto";
import { existsSync, mkdirSync, writeFileSync } from "node:fs";
import { homedir } from "node:os";
import { join } from "node:path";
import {
  runnerArchiveSha256,
  runnerArchiveUrl,
  runnerCommandOf,
  runnerEnvironment,
  runnerLabel,
  runnerName,
} from "../src/workstationRunner.ts";

const repository = "riadmaouchi/PricingDemo";
const runnerDirectory = join(process.cwd(), ".local", "ci-runner");

function run(command: string, args: string[], cwd = runnerDirectory): string {
  return execFileSync(command, args, { cwd, encoding: "utf8", stdio: ["ignore", "pipe", "inherit"] });
}

function tokenFor(purpose: "registration-token" | "remove-token"): string {
  return run("gh", ["api", "-X", "POST", `repos/${repository}/actions/runners/${purpose}`, "--jq", ".token"], process.cwd()).trim();
}

async function install(): Promise<void> {
  mkdirSync(runnerDirectory, { recursive: true });
  if (!existsSync(join(runnerDirectory, "config.sh"))) {
    const archive = Buffer.from(await (await fetch(runnerArchiveUrl())).arrayBuffer());
    const digest = createHash("sha256").update(archive).digest("hex");
    if (digest !== runnerArchiveSha256) {
      throw new Error(`The runner archive has digest ${digest}, expected ${runnerArchiveSha256}.`);
    }
    writeFileSync(join(runnerDirectory, "runner.tar.gz"), archive);
    run("tar", ["-xzf", "runner.tar.gz"]);
  }
  writeFileSync(join(runnerDirectory, ".env"), runnerEnvironment(process.env.PATH ?? "", homedir()));
  run("./config.sh", [
    "--unattended", "--replace", "--url", `https://github.com/${repository}`, "--token", tokenFor("registration-token"),
    "--name", runnerName, "--labels", runnerLabel, "--work", "_work",
  ]);
  run("./svc.sh", ["install"]);
  run("./svc.sh", ["start"]);
  console.log(`Runner ${runnerName} installed and started; jobs go to it once the repository variable CI_RUNS_ON is ["self-hosted","${runnerLabel}"].`);
}

const command = runnerCommandOf(process.argv[2]);
if (command === "install") {
  await install();
} else if (command === "remove") {
  run("./svc.sh", ["uninstall"]);
  run("./config.sh", ["remove", "--token", tokenFor("remove-token")]);
} else {
  console.log(run("./svc.sh", [command]));
}
