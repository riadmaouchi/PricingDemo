type TrustedTypesFactory = {
  createPolicy: (
    name: string,
    rules: { createHTML: (html: string) => string | null; createScriptURL: (url: string) => string | null },
  ) => unknown;
};

export const defaultTrustedTypesPolicy = "default";

export function markupFreeHtmlOf(html: string): string | null {
  return html.includes("<") ? null : html;
}

export function sameOriginScriptUrlOf(url: string, origin: string = globalThis.location?.origin ?? ""): string | null {
  try {
    return new URL(url, origin).origin === origin ? url : null;
  } catch {
    return null;
  }
}

export function requireMarkupFreeHtml(scope: { trustedTypes?: TrustedTypesFactory } = window as never): boolean {
  if (!scope.trustedTypes) {
    return false;
  }
  scope.trustedTypes.createPolicy(defaultTrustedTypesPolicy, {
    createHTML: markupFreeHtmlOf,
    createScriptURL: (url) => sameOriginScriptUrlOf(url),
  });
  return true;
}
