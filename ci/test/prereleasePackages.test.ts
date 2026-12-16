import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { prereleasePackagesOf, prereleaseVerdict, stableReleaseOf } from "../src/prereleasePackages.ts";

const packagesProps = `<Project>
  <PropertyGroup>
    <OrleansVersion>10.4.2</OrleansVersion>
  </PropertyGroup>
  <ItemGroup>
    <PackageVersion Include="Microsoft.Orleans.Sdk" Version="$(OrleansVersion)" />
    <PackageVersion Include="Microsoft.Orleans.Journaling" Version="$(OrleansVersion)-alpha.1" />
    <PackageVersion Include="Microsoft.Orleans.Journaling.Redis" Version="$(OrleansVersion)-alpha.1" />
    <PackageVersion Include="Coyote" Version="1.7.11" />
    <PackageVersion Include="Some.Preview" Version="2.0.0-preview.3" />
  </ItemGroup>
</Project>`;

describe("prerelease packages", () => {
  it("lists the packages pinned to a prerelease, their version properties resolved", () => {
    assert.deepEqual(prereleasePackagesOf(packagesProps), [
      { id: "Microsoft.Orleans.Journaling", version: "10.4.2-alpha.1" },
      { id: "Microsoft.Orleans.Journaling.Redis", version: "10.4.2-alpha.1" },
      { id: "Some.Preview", version: "2.0.0-preview.3" },
    ]);
  });

  it("finds the newest stable release at or beyond the release a prerelease belongs to", () => {
    const journaling = { id: "Microsoft.Orleans.Journaling", version: "10.4.2-alpha.1" };

    assert.equal(stableReleaseOf(journaling, ["10.3.0-alpha.1", "10.4.2-alpha.1", "10.5.0-alpha.1"]), null);
    assert.equal(stableReleaseOf(journaling, ["10.4.1", "10.4.2-alpha.1"]), null);
    assert.equal(stableReleaseOf(journaling, ["10.4.2-alpha.1", "10.4.2", "10.5.0"]), "10.5.0");
    assert.equal(stableReleaseOf({ id: "x", version: "10.4-alpha" }, ["10.4.0"]), "10.4.0");
    assert.equal(stableReleaseOf(journaling, ["11.0.0"]), "11.0.0");
  });

  it("passes while no stable release exists and names the move once one does", () => {
    const journaling = { id: "Microsoft.Orleans.Journaling", version: "10.4.2-alpha.1" };

    assert.deepEqual(prereleaseVerdict([{ dependency: journaling, stable: null }]), {
      passed: true,
      report: "no stable release yet for Microsoft.Orleans.Journaling 10.4.2-alpha.1",
    });
    assert.deepEqual(prereleaseVerdict([{ dependency: journaling, stable: "10.5.0" }]), {
      passed: false,
      report: "stable release available, move to it (decision 0029): Microsoft.Orleans.Journaling 10.4.2-alpha.1 -> 10.5.0",
    });
    assert.equal(prereleaseVerdict([]).report, "no stable release yet for any prerelease package");
  });
});
