import { readFileSync } from "node:fs";
import { createRequire } from "node:module";
import { join } from "node:path";

const requireFrom = createRequire(import.meta.url);

export const tokenContractDirectory = join("src", "TokenLedger", "TokenLedger.Adapters", "Network");
export const tokenContractName = "DeskToken";

interface CompilerFinding {
  severity: string;
  formattedMessage: string;
}

interface CompilerOutput {
  errors?: CompilerFinding[];
  contracts?: Record<string, Record<string, { abi: unknown[]; evm: { bytecode: { object: string } } }>>;
}

interface Compiler {
  compile(input: string, callbacks: { import(path: string): { contents: string } | { error: string } }): string;
}

export function compiledContract(source: string, name: string): string {
  const compiler = requireFrom("solc") as Compiler;
  const file = `${name}.sol`;
  const output = JSON.parse(
    compiler.compile(
      JSON.stringify({
        language: "Solidity",
        sources: { [file]: { content: source } },
        settings: { evmVersion: "cancun", optimizer: { enabled: true, runs: 200 }, metadata: { bytecodeHash: "none" }, outputSelection: { "*": { "*": ["abi", "evm.bytecode.object"] } } },
      }),
      { import: importedSource },
    ),
  ) as CompilerOutput;
  const contract = output.contracts?.[file]?.[name];
  const errors = (output.errors ?? []).filter(({ severity }) => severity === "error");
  if (contract === undefined || errors.length > 0) {
    throw new Error(errors.map(({ formattedMessage }) => formattedMessage).join("\n") || `${file} holds no contract named ${name}`);
  }
  const bytecode = `0x${contract.evm.bytecode.object}`;
  return `${JSON.stringify({ abi: contract.abi, bytecode }, null, 2)}\n`;
}

function importedSource(path: string): { contents: string } | { error: string } {
  try {
    return { contents: readFileSync(requireFrom.resolve(path), "utf8") };
  } catch {
    return { error: `${path} is not installed` };
  }
}
