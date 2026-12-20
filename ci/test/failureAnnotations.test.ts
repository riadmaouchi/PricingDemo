import assert from "node:assert/strict";
import { mkdirSync, mkdtempSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { describe, it } from "node:test";
import { annotationsOfTrx, trxFilesUnder, workflowCommandOf } from "../src/failureAnnotations.ts";

const trx = `<TestRun><Results>
<UnitTestResult testName="Positions.Tests.A_long_position_settles" outcome="Failed"><Output><ErrorInfo>
<Message>Shouldly.ShouldAssertException : position.IsFlat
    should be True but was False</Message>
<StackTrace>   at Shouldly.ShouldlyCoreExtensions.AssertAwesomely()
   at Positions.Tests.A_long_position_settles() in /workspace/tests/Positions.Entities.Tests/ExpirySettlementTests.cs:line 42
   at Other() in /workspace/tests/Positions.Entities.Tests/Other.cs:line 7</StackTrace>
</ErrorInfo></Output></UnitTestResult>
<UnitTestResult testName="Passing" outcome="Passed"><Output></Output></UnitTestResult>
<UnitTestResult testName="NoFrame &lt;T&gt;" outcome="Failed"><Output><ErrorInfo><Message>boom</Message><StackTrace>   at System.Runtime()</StackTrace></ErrorInfo></Output></UnitTestResult>
<UnitTestResult testName="Without message" outcome="Failed"><Output><ErrorInfo><StackTrace>at X() in src/Pricing/Pricing.Entities/Spot.cs:line 3</StackTrace></ErrorInfo></Output></UnitTestResult>
</Results></TestRun>`;

describe("failure annotations", () => {
  it("annotates each failed test on the first line of our code in its stack trace", () => {
    assert.deepEqual(annotationsOfTrx(trx), [
      {
        file: "tests/Positions.Entities.Tests/ExpirySettlementTests.cs",
        line: 42,
        title: "Positions.Tests.A_long_position_settles",
        message: "Shouldly.ShouldAssertException : position.IsFlat\n    should be True but was False",
      },
      { file: "src/Pricing/Pricing.Entities/Spot.cs", line: 3, title: "Without message", message: "Test failed" },
    ]);
  });

  it("writes a GitHub workflow command, escaping what GitHub would read as syntax", () => {
    assert.equal(
      workflowCommandOf({ file: "tests/A.cs", line: 4, title: "Name, with: colon", message: "50% wrong\nsecond line" }),
      "::error file=tests/A.cs,line=4,title=Name%2C with%3A colon::50%25 wrong%0Asecond line",
    );
  });

  it("finds no report when the group was cancelled before writing its reports directory", () => {
    assert.deepEqual(trxFilesUnder(join(mkdtempSync(join(tmpdir(), "ci-reports-")), "missing")), []);
  });

  it("finds the test reports in every folder of the reports directory", () => {
    const reports = mkdtempSync(join(tmpdir(), "ci-reports-"));
    mkdirSync(join(reports, "quality", "tests"), { recursive: true });
    writeFileSync(join(reports, "quality", "tests", "Positions.trx"), "");
    writeFileSync(join(reports, "summary.md"), "");
    assert.deepEqual(trxFilesUnder(reports), [join(reports, "quality", "tests", "Positions.trx")]);
  });
});
