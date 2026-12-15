import { cleanup, render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it } from "vitest";
import packageJson from "../../package.json";
import { deskVersion } from "./deskVersion";
import { StatusBar } from "./StatusBar";

describe("status bar", () => {
  afterEach(cleanup);

  it("shows the version of the desk, a development build when it is not a release", () => {
    render(<StatusBar status="streaming" board={null} now={0} />);

    expect(deskVersion).toBe(`${packageJson.version}-dev`);
    expect(screen.getByText(`Desk ${deskVersion}`)).toBeTruthy();
  });
});
