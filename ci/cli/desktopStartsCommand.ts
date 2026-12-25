import { spawn } from "node:child_process";
import { resolve } from "node:path";

const [application] = process.argv.slice(2);
if (!application) {
  throw new Error("usage: node ci/cli/desktopStartsCommand.ts <application>");
}
const longestStartInMilliseconds = 60_000;
const refusedDeskAddress = "http://desk.pricing.test";
const expected = "the desk address must start with https";

const shell = spawn(resolve(application), [], {
  env: { ...process.env, PRICING_DESK_HOST: refusedDeskAddress },
  stdio: ["ignore", "inherit", "pipe"],
});

const outcome = await new Promise<string>((settle) => {
  let said = "";
  const tooLong = setTimeout(() => settle(`said nothing expected in ${longestStartInMilliseconds} ms: ${said}`), longestStartInMilliseconds);
  shell.on("error", (error) => settle(`did not start: ${error.message}`));
  shell.on("exit", (code) => settle(`stopped by itself with ${code}: ${said}`));
  shell.stderr.setEncoding("utf8");
  shell.stderr.on("data", (text: string) => {
    said += text;
    if (said.includes(expected)) {
      clearTimeout(tooLong);
      setTimeout(() => settle(""), 3_000);
    }
  });
});

shell.kill();
if (outcome !== "") {
  process.stderr.write(`The desktop cockpit ${outcome}\n`);
  process.exit(1);
}
process.stdout.write("The desktop cockpit starts and explains a refused desk address\n");
process.exit(0);
