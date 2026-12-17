import { request } from "node:http";

const [deskUrl = "http://localhost:8080"] = process.argv.slice(2);

const pageHeaders = {
  "content-security-policy": [
    "default-src 'self'",
    "script-src 'self'",
    "object-src 'none'",
    "base-uri 'self'",
    "frame-ancestors 'none'",
    "require-trusted-types-for 'script'",
    "trusted-types default",
  ],
  "x-content-type-options": ["nosniff"],
  "x-frame-options": ["DENY"],
  "referrer-policy": ["no-referrer"],
  "cross-origin-opener-policy": ["same-origin"],
  "permissions-policy": ["camera=()"],
};
const assetHeaders = {
  "x-content-type-options": ["nosniff"],
  "cross-origin-resource-policy": ["same-origin"],
  "cache-control": ["immutable"],
};

function missing(response, expected) {
  return Object.entries(expected).flatMap(([name, fragments]) => {
    const value = response.headers.get(name) ?? "";
    return fragments.filter((fragment) => !value.includes(fragment)).map((fragment) => `${name} lacks ${fragment}`);
  });
}

const page = await fetch(new URL("/", deskUrl));
const html = await page.text();
const asset = /\/assets\/[^"]+\.js/.exec(html)?.[0];
if (!asset) {
  process.stderr.write(`no script asset in ${deskUrl}/\n`);
  process.exit(1);
}
const script = await fetch(new URL(asset, deskUrl));
const failures = [
  ...missing(page, pageHeaders).map((failure) => `/ ${failure}`),
  ...missing(script, assetHeaders).map((failure) => `${asset} ${failure}`),
];
const pageAsHost = (host) =>
  new Promise((resolve, reject) => {
    const url = new URL("/", deskUrl);
    request({ hostname: url.hostname, port: url.port, path: "/", headers: { host } }, (response) => {
      let body = "";
      response.setEncoding("utf8");
      response.on("data", (chunk) => {
        body += chunk;
      });
      response.on("end", () => resolve(body));
    })
      .on("error", reject)
      .end();
  });
const entryOf = (pageHtml) => /\/assets\/(cockpit|client)-[^"]+\.js/.exec(pageHtml)?.[1];
const [deskEntry, clientEntry] = await Promise.all([
  pageAsHost("desk.pricing.test"),
  pageAsHost("client.pricing.test"),
]);
if (entryOf(deskEntry) !== "cockpit") {
  failures.push("the desk host does not serve the cockpit page");
}
if (entryOf(clientEntry) !== "client") {
  failures.push("the client host does not serve the client site page");
}
if (failures.length > 0) {
  process.stderr.write(`${failures.join("\n")}\n`);
  process.exit(1);
}
process.stdout.write(`security headers of the desk served by ${deskUrl}: page and ${asset} as expected\n`);
