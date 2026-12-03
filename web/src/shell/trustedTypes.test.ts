import { describe, expect, it, vi } from "vitest";
import { defaultTrustedTypesPolicy, markupFreeHtmlOf, requireMarkupFreeHtml } from "./trustedTypes";

describe("the default Trusted Types policy", () => {
  it("lets through the style sheets that Radix writes as text", () => {
    const radixStyleSheet = "[data-radix-select-viewport]{scrollbar-width:none;}";

    expect(markupFreeHtmlOf(radixStyleSheet)).toBe(radixStyleSheet);
  });

  it("refuses any string that would create an element", () => {
    expect(markupFreeHtmlOf("<img src=x onerror=alert(1)>")).toBeNull();
    expect(markupFreeHtmlOf("text <script></script>")).toBeNull();
  });

  it("is registered as the default policy where the browser enforces Trusted Types", () => {
    const createPolicy = vi.fn();

    expect(requireMarkupFreeHtml({ trustedTypes: { createPolicy } })).toBe(true);

    expect(createPolicy).toHaveBeenCalledWith(defaultTrustedTypesPolicy, { createHTML: markupFreeHtmlOf });
  });

  it("does nothing where the browser has no Trusted Types", () => {
    expect(requireMarkupFreeHtml({})).toBe(false);
  });
});
