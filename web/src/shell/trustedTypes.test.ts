import { describe, expect, it, vi } from "vitest";
import {
  defaultTrustedTypesPolicy,
  markupFreeHtmlOf,
  requireMarkupFreeHtml,
  sameOriginScriptUrlOf,
} from "./trustedTypes";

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

    expect(createPolicy).toHaveBeenCalledWith(defaultTrustedTypesPolicy, {
      createHTML: markupFreeHtmlOf,
      createScriptURL: expect.any(Function),
    });
    const rules = createPolicy.mock.calls[0]?.[1] as { createScriptURL: (url: string) => string | null } | undefined;
    expect(rules?.createScriptURL("https://evil.example/worker.js")).toBeNull();
  });

  it("does nothing where the browser has no Trusted Types", () => {
    expect(requireMarkupFreeHtml({})).toBe(false);
  });

  it("lets the desk load its own workers and nothing from another origin", () => {
    const origin = "https://pricing.localtest.me:8443";

    expect(sameOriginScriptUrlOf("/assets/hubWorker-abc.js", origin)).toBe("/assets/hubWorker-abc.js");
    expect(sameOriginScriptUrlOf(`${origin}/assets/hubWorker-abc.js`, origin)).toBe(
      `${origin}/assets/hubWorker-abc.js`,
    );
    expect(sameOriginScriptUrlOf("https://cdn.example/worker.js", origin)).toBeNull();
    expect(sameOriginScriptUrlOf("data:text/javascript,alert(1)", origin)).toBeNull();
    expect(sameOriginScriptUrlOf("http://[::1", origin)).toBeNull();
  });
});
