import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { join } from "node:path";
import { describe, it } from "node:test";
import { compiledContract, tokenContractDirectory, tokenContractName } from "../tokenContract.ts";

const kept = (extension: string) => readFileSync(join(import.meta.dirname, "..", "..", tokenContractDirectory, `${tokenContractName}.${extension}`), "utf8");

describe("token contract", () => {
  it("is shipped as its source compiles: run node eng/compileTokenContractCommand.ts after changing it", () => {
    assert.equal(kept("json"), compiledContract(kept("sol"), tokenContractName));
  });

  it("refuses a source that does not compile, with the reason", () => {
    assert.throws(() => compiledContract("contract Broken { uint256 value = true; }", "Broken"), /TypeError/);
  });

  it("refuses a source without the contract asked for", () => {
    assert.throws(() => compiledContract("contract Other {}", "Missing"), /no contract named Missing/);
  });

  it("names the library that is not installed", () => {
    assert.throws(() => compiledContract('import "missing/Library.sol"; contract Lost {}', "Lost"), /missing\/Library\.sol is not installed/);
  });
});
