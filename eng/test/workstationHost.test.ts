import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { availableMegabytesOf, hostKindOf, hostNameOf, workstationHostOf } from "../workstationHost.ts";

describe("workstation host", () => {
  it("runs the platform in a Podman machine on macOS and Windows, directly on Linux and WSL", () => {
    assert.equal(hostKindOf("darwin", undefined), "podman-machine");
    assert.equal(hostKindOf("win32", undefined), "podman-machine");
    assert.equal(hostKindOf("linux", undefined), "linux");
    assert.equal(hostKindOf("linux", ""), "linux");
  });

  it("lets the developer choose the host, and refuses an unknown one", () => {
    assert.equal(hostKindOf("linux", "podman-machine"), "podman-machine");
    assert.equal(hostKindOf("darwin", "linux"), "linux");
    assert.throws(() => hostKindOf("linux", "docker"), /PRICING_WORKSTATION_HOST is docker/);
  });

  it("names the system that gets disk space and time back", () => {
    assert.deepEqual(["darwin", "win32", "linux", "freebsd"].map(hostNameOf), ["macOS", "Windows", "Linux", "freebsd"]);
  });

  it("reaches a Podman machine over SSH, keeps its rootful connection and reads the API server through the load balancer port", () => {
    const host = workstationHostOf("podman-machine", "pricing", "darwin");

    assert.deepEqual(host.inMachine("free -m"), { tool: "podman", args: ["machine", "ssh", "pricing", "free -m"] });
    assert.deepEqual(host.state, { tool: "podman", args: ["machine", "inspect", "pricing", "--format", "{{.State}}"] });
    assert.deepEqual(host.start, { tool: "podman", args: ["machine", "start", "pricing"] });
    assert.equal(host.isRunning("running\n"), true);
    assert.equal(host.isRunning("stopped"), false);
    assert.equal(host.connection, "pricing-root");
    assert.equal(host.apiServerReachedThroughLoadBalancerPort, true);
    assert.equal(host.containerHost, undefined);
    assert.equal(host.hostName, "macOS");
  });

  it("runs machine commands locally on Linux, against the rootful Podman socket, with routable cluster nodes", () => {
    const host = workstationHostOf("linux", "pricing", "linux");

    assert.deepEqual(host.inMachine("sudo fstrim --all --verbose"), { tool: "sh", args: ["-s"], input: "sudo fstrim --all --verbose" });
    assert.deepEqual(host.state, { tool: "systemctl", args: ["is-active", "podman.socket"] });
    assert.deepEqual(host.start, { tool: "sudo", args: ["systemctl", "start", "podman.socket"] });
    assert.equal(host.isRunning("active\n"), true);
    assert.equal(host.isRunning("inactive"), false);
    assert.equal(host.connection, "pricing-root");
    assert.equal(host.apiServerReachedThroughLoadBalancerPort, false);
    assert.equal(host.containerHost, "unix:///run/podman/podman.sock");
  });

  it("reads the memory still available in the machine", () => {
    const free = "               total        used        free      shared  buff/cache   available\nMem:           11962        8120         512          10        3330        3641\nSwap:              0           0           0";

    assert.equal(availableMegabytesOf(free), 3641);
    assert.equal(availableMegabytesOf(""), 0);
  });
});
