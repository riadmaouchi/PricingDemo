import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { freeBytesCommand, gigabytesOf, isWslOf, trustInTheUserStoreCommand, windowsDriveOf } from "../windowsHost.ts";

describe("windows host", () => {
  it("recognises WSL by its interop or by the name of its distribution", () => {
    assert.equal(isWslOf(undefined, true), true);
    assert.equal(isWslOf("Ubuntu-24.04", false), true);
    assert.equal(isWslOf("", false), false);
    assert.equal(isWslOf(undefined, false), false);
  });

  it("finds the Windows drive that holds the WSL disks", () => {
    assert.equal(windowsDriveOf(String.raw`C:\Users\ada\AppData\Local`), "C");
    assert.equal(windowsDriveOf(String.raw` d:\Data `), "D");
    assert.equal(windowsDriveOf("/home/ada"), undefined);
    assert.equal(windowsDriveOf(""), undefined);
  });

  it("reads the free gigabytes PowerShell reports, and nothing from an empty or wrong answer", () => {
    assert.equal(gigabytesOf("42949672960\r\n"), 40);
    assert.equal(gigabytesOf("1073741823"), 0);
    assert.equal(gigabytesOf(""), undefined);
    assert.equal(gigabytesOf("Get-PSDrive : Cannot find drive"), undefined);
    assert.equal(gigabytesOf("-1"), undefined);
  });

  it("asks PowerShell for the free space of one drive and certutil to trust a certificate for the user only", () => {
    assert.deepEqual(freeBytesCommand("D"), ["-NoProfile", "-NonInteractive", "-Command", "(Get-PSDrive -Name D).Free"]);
    assert.deepEqual(trustInTheUserStoreCommand(String.raw`\\wsl$\Ubuntu\tmp\gateway.crt`), ["-user", "-addstore", "-f", "Root", String.raw`\\wsl$\Ubuntu\tmp\gateway.crt`]);
  });
});
