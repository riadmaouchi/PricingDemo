import { toast } from "sonner";
import { describe, expect, it, vi } from "vitest";
import { toastOnDemand } from "./toastOnDemand";

vi.mock("sonner", () => ({ toast: { success: vi.fn(), error: vi.fn() } }));

describe("notices loaded on demand", () => {
  it("tells a success and a failure once the notice library has loaded, with their options", async () => {
    toastOnDemand.success("Parameters changed", { description: "BTC" });
    toastOnDemand.error("Change refused");

    await vi.waitFor(() => expect(toast.error).toHaveBeenCalledWith("Change refused"));
    expect(toast.success).toHaveBeenCalledWith("Parameters changed", { description: "BTC" });
  });
});
