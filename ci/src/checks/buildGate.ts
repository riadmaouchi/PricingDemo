import { lastLines } from "../testReports.js";
import { webWorkspace } from "./deskWorkspace.js";
import { compiledWorkspace } from "./dotnetWorkspace.js";
import type { Pipeline } from "./pipeline.js";

export function build(pipeline: Pipeline): Promise<string> {
  return compiledWorkspace(pipeline).stdout();
}

export async function buildGate(pipeline: Pipeline): Promise<string> {
  const [dotnet, desk] = await Promise.all([
    compiledWorkspace(pipeline).stdout(),
    webWorkspace(pipeline).withExec(["npx", "tsc", "-p", ".", "--noEmit"]).stdout(),
  ]);
  return `${lastLines(dotnet, 5)}\n${desk}desk types checked`;
}
