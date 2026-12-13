import { existsSync, readFileSync } from "node:fs";
import { planOfCommandLine } from "./ciPlan.ts";

const repositoryRoot = new URL("../../", import.meta.url);
console.log(JSON.stringify(planOfCommandLine(process.argv.slice(2), readFileSync(0, "utf8"), (path) => JSON.parse(readFileSync(new URL(path, repositoryRoot), "utf8")), (path) => existsSync(new URL(`web/${path}`, repositoryRoot)))));
