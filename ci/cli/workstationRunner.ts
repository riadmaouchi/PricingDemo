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
  runnerNames,
} from "../src/workstationRunner.ts";

const repository = "riadmaouchi/PricingDemo";
const runnersDirectory = join(process.cwd(), ".local", "ci-runner");
const archive = join(runnersDirectory, "runner.tar.gz");

function run(command: string, args: string[], cwd: string): string {
  return execFileSync(command, args, { cwd, encoding: "utf8", stdio: ["ignore", "pipe", "inherit"] });
}

function tokenFor(purpose: "registration-token" | "remove-token"): string {
  return run("gh", ["api", "-X", "POST", `repos/${repository}/actions/runners/${purpose}`, "--jq", ".token"], process.cwd()).trim();
}

async function verifiedArchive(): Promise<void> {
  mkdirSync(runnersDirectory, { recursive: true });
  if (existsSync(archive)) {
    return;
  }
  const downloaded = Buffer.from(await (await fetch(runnerArchiveUrl())).arrayBuffer());
  const digest = createHash("sha256").update(downloaded).digest("hex");
  if (digest !== runnerArchiveSha256) {
    throw new Error(`The runner archive has digest ${digest}, expected ${runnerArchiveSha256}.`);
  }
  writeFileSync(archive, downloaded);
}

async function install(): Promise<void> {
  await verifiedArchive();
  for (const name of runnerNames()) {
    const directory = join(runnersDirectory, name);
    mkdirSync(directory, { recursive: true });
    if (!existsSync(join(directory, "bin", "Runner.Listener"))) {
      run("tar", ["-xzf", archive], directory);
    }
    writeFileSync(join(directory, ".env"), runnerEnvironment(process.env.PATH ?? "", homedir()));
    if (!existsSync(join(directory, ".runner"))) {
      run("./config.sh", [
        "--unattended", "--replace", "--url", `https://github.com/${repository}`, "--token", tokenFor("registration-token"),
        "--name", name, "--labels", runnerLabel, "--work", "_work",
      ], directory);
    }
    if (!existsSync(join(directory, ".service"))) {
      run("./svc.sh", ["install"], directory);
    }
    if (!isRunning(directory)) {
      run("./svc.sh", ["start"], directory);
    }
  }
  console.log(`Runners ${runnerNames().join(", ")} started; jobs go to them while the repository variable CI_RUNS_ON is ["self-hosted","${runnerLabel}"].`);
}

function isRunning(directory: string): boolean {
  return /^\d+\s+\S+\s+actions\.runner\./m.test(run("./svc.sh", ["status"], directory));
}

function remove(): void {
  for (const name of runnerNames()) {
    const directory = join(runnersDirectory, name);
    if (existsSync(join(directory, "svc.sh"))) {
      run("./svc.sh", ["uninstall"], directory);
      run("./config.sh", ["remove", "--token", tokenFor("remove-token")], directory);
    }
  }
}

const command = runnerCommandOf(process.argv[2]);
if (command === "install") {
  await install();
} else if (command === "remove") {
  remove();
} else {
  for (const name of runnerNames()) {
    console.log(`${name}: ${run("./svc.sh", [command], join(runnersDirectory, name)).trim()}`);
  }
}
