import { readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { compiledContract, tokenContractDirectory, tokenContractName } from "./tokenContract.ts";

const source = join(process.cwd(), tokenContractDirectory, `${tokenContractName}.sol`);
const compiled = join(process.cwd(), tokenContractDirectory, `${tokenContractName}.json`);
writeFileSync(compiled, compiledContract(readFileSync(source, "utf8"), tokenContractName));
console.log(`compiled ${source}`);
