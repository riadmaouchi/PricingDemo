import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { parse } from "yaml";
import { hubbleConverged, withApiServerMemoryLimit } from "../workstationMachine.ts";

const manifest = (env: string) => `apiVersion: v1\nkind: Pod\nspec:\n  containers:\n    - name: kube-apiserver\n${env}`;

describe("workstation machine", () => {
  it("caps the API server heap once, replacing a different limit", () => {
    const capped = withApiServerMemoryLimit(manifest("      env:\n        - name: GOMEMLIMIT\n          value: 1GiB\n        - name: OTHER\n          value: kept\n"), "1536MiB");

    assert.deepEqual((parse(capped ?? "") as { spec: { containers: { env: unknown[] }[] } }).spec.containers[0]?.env, [{ name: "OTHER", value: "kept" }, { name: "GOMEMLIMIT", value: "1536MiB" }]);
    assert.equal(withApiServerMemoryLimit(capped ?? "", "1536MiB"), undefined);
    assert.match(withApiServerMemoryLimit(manifest(""), "1GiB") ?? "", /GOMEMLIMIT/);
    assert.throws(() => withApiServerMemoryLimit("spec:\n  containers: []\n", "1GiB"), /no container/);
  });

  it("knows Hubble is on with one relay, off without one, both once the Cilium release is ready", () => {
    assert.ok(hubbleConverged("on", "True", "1"));
    assert.ok(hubbleConverged("off", "True", ""));
    assert.ok(!hubbleConverged("on", "False", "1"));
    assert.ok(!hubbleConverged("off", "True", "1"));
  });
});
