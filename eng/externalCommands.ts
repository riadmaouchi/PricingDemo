import { execFileSync, spawnSync } from "node:child_process";
import { resolve } from "node:path";
import { setTimeout as waitFor } from "node:timers/promises";
import { installedTool } from "./installedTools.ts";

export const repositoryRoot = resolve(import.meta.dirname, "..");
export const stateDirectory = resolve(repositoryRoot, ".local");

export interface CommandOptions {
  cwd?: string;
  env?: NodeJS.ProcessEnv;
  input?: string;
}

const environmentOf = (options: CommandOptions) => (options.env ? { ...process.env, ...options.env } : process.env);

export function run(command: string, args: readonly string[], options: CommandOptions = {}): void {
  execFileSync(installedTool(command), args, { cwd: options.cwd, env: environmentOf(options), input: options.input, stdio: [options.input === undefined ? "inherit" : "pipe", "inherit", "inherit"] });
}

export function quietly(command: string, args: readonly string[], options: CommandOptions = {}): void {
  execFileSync(installedTool(command), args, { cwd: options.cwd, env: environmentOf(options), input: options.input, stdio: [options.input === undefined ? "ignore" : "pipe", "ignore", "inherit"] });
}

export function output(command: string, args: readonly string[], options: CommandOptions = {}): string {
  return execFileSync(installedTool(command), args, { cwd: options.cwd, env: environmentOf(options), input: options.input, encoding: "utf8", maxBuffer: 256 * 1024 * 1024, stdio: ["pipe", "pipe", "pipe"] }).trim();
}

export function succeeds(command: string, args: readonly string[], options: CommandOptions = {}): boolean {
  try {
    return spawnSync(installedTool(command), args, { cwd: options.cwd, env: environmentOf(options), input: options.input, stdio: ["pipe", "ignore", "ignore"] }).status === 0;
  } catch {
    return false;
  }
}

export function outputOrNothing(command: string, args: readonly string[], options: CommandOptions = {}): string {
  try {
    return output(command, args, options);
  } catch {
    return "";
  }
}

export const pause = (seconds: number) => waitFor(seconds * 1000);

export const announce = (step: string) => console.log(`\n\u001b[1;34m▶ ${step}\u001b[0m`);

export const linesOf = (text: string) => text.split("\n").map((line) => line.trim()).filter((line) => line.length > 0);
