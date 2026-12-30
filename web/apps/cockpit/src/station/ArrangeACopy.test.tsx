import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import i18next from "i18next";
import { toast } from "sonner";
import { Router } from "wouter";
import { memoryLocation } from "wouter/memory-location";
import type { StationCopy } from "../workspaces/stationWorkspace";
import { ArrangeACopy } from "./ArrangeACopy";

function shown(copy: (name: string) => Promise<StationCopy>) {
  const location = memoryLocation({ path: "/station", record: true });
  render(
    <Router hook={location.hook}>
      <ArrangeACopy copy={copy} />
    </Router>,
  );
  fireEvent.click(button());
  return () => location.history.at(-1);
}

const button = () => screen.getByRole("button", { name: i18next.t("station.arrangeACopy") });

describe("arranging a copy of the station", () => {
  const refused = vi.spyOn(toast, "error");
  beforeEach(() => refused.mockClear());

  it("copies it once, then opens the workspaces", async () => {
    const copy = vi.fn(async () => "copied" as const);
    const shownAt = shown(copy);
    expect(button()).toBeDisabled();

    await waitFor(() => expect(shownAt()).toBe("/workspaces"));
    expect(copy).toHaveBeenCalledExactlyOnceWith(i18next.t("station.copyName"));
    expect(refused).not.toHaveBeenCalled();
  });

  it.each([
    ["station.tooManyWorkspaces", async () => "tooMany" as const],
    ["station.notCopied", async () => Promise.reject(new Error("gateway away"))],
  ])("stays on the station and says why: %s", async (reason, copy) => {
    const shownAt = shown(copy);

    await waitFor(() => expect(refused).toHaveBeenCalledWith(i18next.t(reason)));
    expect(button()).toBeEnabled();
    expect(shownAt()).toBe("/station");
  });
});
