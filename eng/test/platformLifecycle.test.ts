import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { linesOf, output, outputOrNothing, succeeds } from "../externalCommands.ts";
import { applicationsNotDelivered, type Pod, podsNotReady, waitingReason } from "../platformDelivery.ts";
import { isWithin, setClockCommandAt } from "../workstationClock.ts";
import { connectArguments, nodeAddressesOf, nodeAddressesText, withMissingNodes } from "../workstationNodes.ts";
import { platformSummary } from "../workstationPlatformSummary.ts";

const pod = (status: Pod["status"]): Pod => ({ metadata: { name: "gateway-1", namespace: "pricing" }, status });

describe("platform delivery", () => {
  it("lists the applications that are not synced and healthy with their reason", () => {
    const lines = applicationsNotDelivered([
      { metadata: { name: "cert-manager" }, status: { sync: { status: "Synced" }, health: { status: "Healthy" } } },
      { metadata: { name: "pricing-platform" }, status: { sync: { status: "OutOfSync" }, health: { status: "Degraded" }, operationState: { message: "waiting for healthy state of Job/desk-roles" } } },
      { metadata: { name: "envoy-gateway" }, status: { conditions: [{ message: "ComparisonError: timeout" }] } },
    ]);

    assert.deepEqual(lines, [`  ${"pricing-platform".padEnd(24)} OutOfSync/Degraded  waiting for healthy state of Job/desk-roles`, `  ${"envoy-gateway".padEnd(24)} Unknown/Unknown  ComparisonError: timeout`]);
    assert.deepEqual(applicationsNotDelivered([]), ["  no application declared yet"]);
  });

  it("tells why a pod is not ready: waiting container, unready container, unscheduled pod", () => {
    assert.equal(waitingReason(pod({ phase: "Pending", initContainerStatuses: [{ name: "migrate", state: { waiting: { reason: "ImagePullBackOff", message: "pull failed" } } }] })), "migrate: ImagePullBackOff pull failed");
    assert.equal(waitingReason(pod({ phase: "Running", containerStatuses: [{ name: "gateway", ready: false }] })), "gateway: not ready");
    assert.equal(waitingReason(pod({ phase: "Pending", conditions: [{ status: "True" }, { status: "False", message: "0/2 nodes are available" }] })), "Pending 0/2 nodes are available");
    assert.equal(waitingReason(pod({ phase: "Running", initContainerStatuses: [{ name: "copy", ready: false }], containerStatuses: [{ name: "gateway", ready: true }] })), undefined);
    assert.deepEqual(podsNotReady([pod({ phase: "Running", containerStatuses: [{ name: "gateway", ready: false }] }), pod({ phase: "Running", containerStatuses: [{ name: "gateway", ready: true }] })]), ["  pricing/gateway-1 gateway: not ready"]);
  });
});

describe("workstation nodes", () => {
  it("reads and writes the recorded addresses, with or without IPv6", () => {
    const addresses = nodeAddressesOf("pricing-cp 10.89.0.2 fd00::2\npricing-worker 10.89.0.3\n\n");

    assert.deepEqual(addresses, [{ node: "pricing-cp", ipv4: "10.89.0.2", ipv6: "fd00::2" }, { node: "pricing-worker", ipv4: "10.89.0.3", ipv6: "" }]);
    assert.equal(nodeAddressesText(addresses), "pricing-cp 10.89.0.2 fd00::2\npricing-worker 10.89.0.3 \n");
  });

  it("keeps the recorded address of a node and adds the nodes never recorded", () => {
    const recorded = [{ node: "cp", ipv4: "10.0.0.2", ipv6: "" }];

    assert.deepEqual(withMissingNodes(recorded, [{ node: "cp", ipv4: "10.0.0.9", ipv6: "" }, { node: "worker", ipv4: "10.0.0.3", ipv6: "" }]), [recorded[0], { node: "worker", ipv4: "10.0.0.3", ipv6: "" }]);
  });

  it("connects a node again on its recorded addresses and name", () => {
    assert.deepEqual(connectArguments({ node: "cp", ipv4: "10.0.0.2", ipv6: "fd00::2" }), ["network", "connect", "--ip", "10.0.0.2", "--ip6", "fd00::2", "--alias", "cp", "kind", "cp"]);
    assert.deepEqual(connectArguments({ node: "cp", ipv4: "10.0.0.2", ipv6: "" }), ["network", "connect", "--ip", "10.0.0.2", "--alias", "cp", "kind", "cp"]);
  });
});

describe("workstation platform", () => {
  it("accepts a clock skew up to the maximum either way", () => {
    assert.ok(isWithin(-2, 2));
    assert.ok(isWithin(2, 2));
    assert.ok(!isWithin(3, 2));
  });

  it("sets the machine clock to the second of the host when no time server answers", () => {
    assert.equal(setClockCommandAt(1_797_754_674_987), "sudo date -u -s @1797754674 >/dev/null");
  });

  it("prints the addresses and accounts of the platform, Grafana only when monitoring is on", () => {
    const access = { publicHost: "pricing.localtest.me", publicHttpsPort: "8443", monitoringOn: true, kubeconfig: "/k" };

    const summary = platformSummary(access);

    assert.match(summary, /Desk UI {10}https:\/\/pricing\.localtest\.me:8443/);
    assert.match(summary, /Client site {6}https:\/\/client\.pricing\.localtest\.me:8443\/client\.html/);
    assert.match(summary, /Client account {3}client \/ client/);
    assert.match(summary, /\(platform-admin\)/);
    assert.match(summary, /kubectl -n argocd get secret argocd-initial-admin-secret -o go-template='\{\{index \.data "password" \| base64decode\}\}'/);
    assert.match(summary, /get secret grafana-admin/);
    assert.match(summary, /grafana\.pricing\.localtest\.me:8443 {10}\(admin\)/);
    const withoutMonitoring = platformSummary({ ...access, monitoringOn: false });
    assert.match(withoutMonitoring, /mise run platform:monitoring on/);
    assert.doesNotMatch(withoutMonitoring, /grafana-admin/);
  });

  it("runs external commands and reads their output", () => {
    assert.equal(output(process.execPath, ["-e", "console.log(' answer ')"]), "answer");
    assert.equal(outputOrNothing(process.execPath, ["-e", "process.exit(3)"]), "");
    assert.ok(succeeds(process.execPath, ["-e", "0"]));
    assert.ok(!succeeds(process.execPath, ["-e", "process.exit(1)"]));
    assert.deepEqual(linesOf(" a \n\n b\n"), ["a", "b"]);
  });
});
