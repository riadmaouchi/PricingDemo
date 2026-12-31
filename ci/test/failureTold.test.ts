import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { commentBodyOf } from "../src/pullRequestReport.ts";
import { failureTold, groupSummary } from "../src/testReports.ts";

const failedCommand = (stdout: string, stderr: string, cmd = ["dotnet", "restore", "--locked-mode"]) =>
  Object.assign(new Error("exit code: 1"), { cmd, exitCode: 1, stdout, stderr });

const numberedLines = (count: number, name: string) => Array.from({ length: count }, (_, index) => `${name} ${index + 1}`).join("\n");

describe("what a report says of a failure", () => {
  it("names the command that failed after the end of what it wrote", () => {
    assert.equal(failureTold(failedCommand("error NU1301: no answer\n", "")), "error NU1301: no answer\nexit code 1 of: dotnet restore --locked-mode");
  });

  it("keeps the command and both outputs in the summary of a group, however long they are", () => {
    const summary = groupSummary("contracts", false, failureTold(failedCommand(numberedLines(500, "out"), numberedLines(500, "err"))), []);
    for (const told of ["out 500", "err 500", "exit code 1 of: dotnet restore --locked-mode"]) {
      assert.ok(summary.includes(told), told);
    }
  });

  it("keeps the command and the errors in the comment of the pull request when one line is very long", () => {
    const summary = groupSummary("contracts", false, failureTold(failedCommand("x".repeat(90_000), "no answer")), []);
    const comment = commentBodyOf({ group: "contracts", passed: false, summary, runUrl: "https://example.com/run" });
    for (const told of ["no answer", "exit code 1 of: dotnet restore --locked-mode"]) {
      assert.ok(comment.includes(told), told);
    }
  });

  it("tells a script on one line, cut when it is long", () => {
    const told = failureTold(failedCommand("", "", ["sh", "-c", `first\n${"x".repeat(1_000)}`]));
    assert.equal(told.split("\n").length, 1);
    assert.ok(told.startsWith("exit code 1 of: sh -c first xxx"));
    assert.ok(told.length < 350);
  });

  it("gives the message of any other error, and the text of what is not one", () => {
    assert.equal(failureTold(new Error("desk tests failed")), "desk tests failed");
    assert.equal(failureTold("cut"), "cut");
  });
});
