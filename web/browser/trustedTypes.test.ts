import { requireMarkupFreeHtml } from "@pricing/desk-kit/shell/trustedTypes";

type FrameScope = Window & { trustedTypes?: NonNullable<Parameters<typeof requireMarkupFreeHtml>[0]>["trustedTypes"] };

async function frameRequiringTrustedTypes(): Promise<FrameScope> {
  const frame = document.createElement("iframe");
  frame.srcdoc = `<meta http-equiv="Content-Security-Policy" content="require-trusted-types-for 'script'; trusted-types default"><p></p>`;
  const loaded = new Promise((resolve) => frame.addEventListener("load", resolve, { once: true }));
  document.body.append(frame);
  await loaded;
  return frame.contentWindow as FrameScope;
}

function paragraphOf(scope: Window): HTMLParagraphElement {
  const paragraph = scope.document.querySelector<HTMLParagraphElement>("p");
  if (!paragraph) {
    throw new Error("the frame has no paragraph");
  }
  return paragraph;
}

describe("Trusted Types enforced by the browser", () => {
  afterEach(() => document.querySelector("iframe")?.remove());

  it("refuses every string until the desk registers its policy", async () => {
    const paragraph = paragraphOf(await frameRequiringTrustedTypes());

    expect(() => {
      paragraph.innerHTML = "BTC";
    }).toThrow();
  });

  it("lets text through once the policy is registered, and never markup", async () => {
    const scope = await frameRequiringTrustedTypes();
    const paragraph = paragraphOf(scope);

    expect(requireMarkupFreeHtml(scope as Parameters<typeof requireMarkupFreeHtml>[0])).toBe(true);
    paragraph.innerHTML = "BTC";

    expect(paragraph.textContent).toBe("BTC");
    expect(() => {
      paragraph.innerHTML = "<b>BTC</b>";
    }).toThrow();
    expect(paragraph.textContent).toBe("BTC");
  });
});
