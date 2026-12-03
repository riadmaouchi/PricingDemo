type TrustedTypesFactory = {
  createPolicy: (name: string, rules: { createHTML: (html: string) => string | null }) => unknown;
};

export const defaultTrustedTypesPolicy = "default";

export function markupFreeHtmlOf(html: string): string | null {
  return html.includes("<") ? null : html;
}

export function requireMarkupFreeHtml(scope: { trustedTypes?: TrustedTypesFactory } = window as never): boolean {
  if (!scope.trustedTypes) {
    return false;
  }
  scope.trustedTypes.createPolicy(defaultTrustedTypesPolicy, { createHTML: markupFreeHtmlOf });
  return true;
}
