import { createHash, randomBytes } from "node:crypto";

const htmlEntities: Record<string, string> = { "&amp;": "&", "&lt;": "<", "&gt;": ">", "&quot;": '"', "&#39;": "'", "&#x27;": "'" };
export const unescapedHtml = (text: string) => text.replace(/&(?:amp|lt|gt|quot|#39|#x27);/g, (entity) => htmlEntities[entity] ?? entity);

export function formAction(page: string): string {
  const action = /action="([^"]+)"/i.exec(page)?.[1];
  if (action === undefined) {
    throw new Error("no form in the page: is the identity provider answering?");
  }
  return unescapedHtml(action);
}

export function hiddenFields(page: string): URLSearchParams {
  const fields = new URLSearchParams();
  for (const input of page.match(/<input[^>]*>/gi) ?? []) {
    const name = /name="([^"]+)"/i.exec(input)?.[1];
    const value = /value="([^"]*)"/i.exec(input)?.[1];
    if (name !== undefined && value !== undefined) {
      fields.append(name, unescapedHtml(value));
    }
  }
  return fields;
}

export const asksForANewPassword = (page: string) => page.includes('name="password-new"');

export function proofKey(verifier = randomBytes(48).toString("base64url")) {
  return { verifier, challenge: createHash("sha256").update(verifier).digest("base64url") };
}

export function authorizationCodeOf(location: string): string {
  const code = new URL(location).searchParams.get("code");
  if (!code) {
    throw new Error(`the identity provider did not answer with a code: ${location}`);
  }
  return code;
}

export function resourceMetadataOf(headers: string): string | undefined {
  return /^www-authenticate:.*resource_metadata="([^"]+)"/im.exec(headers)?.[1];
}

export const serverSentData = (body: string) =>
  body
    .split("\n")
    .filter((line) => line.startsWith("data: "))
    .map((line) => line.slice("data: ".length))
    .join("\n");
