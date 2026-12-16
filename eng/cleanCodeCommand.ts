import { join } from "node:path";
import { repositoryRoot, run } from "./externalCommands.ts";

const web = join(repositoryRoot, "web");
run("dotnet", ["format", "PricingDemo.slnx"], { cwd: repositoryRoot });
run(join(web, "node_modules", ".bin", "biome"), ["check", "--write", "."], { cwd: web });
run(join(web, "node_modules", ".bin", "knip"), ["--no-progress", "--fix", "--fix-type", "exports,types"], { cwd: web });
run("mise", ["run", "code:inspect"], { cwd: repositoryRoot });
