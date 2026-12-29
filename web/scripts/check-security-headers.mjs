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
const explorationHeaders = {
  "content-security-policy": [
    "default-src 'none'",
    "script-src 'self' blob: 'wasm-unsafe-eval'",
    "connect-src 'self'",
    "form-action 'none'",
    "frame-ancestors https://desk.pricing.test:8443",
  ],
  "x-content-type-options": ["nosniff"],
  "referrer-policy": ["no-referrer"],
  "permissions-policy": ["camera=()"],
};
const missingScript = await fetch(new URL("/assets/of-an-earlier-delivery.js", deskUrl));
const failures = [
  ...missing(page, pageHeaders).map((failure) => `/ ${failure}`),
  ...missing(script, assetHeaders).map((failure) => `${asset} ${failure}`),
];
const answerAsHost = (host, path = "/") =>
  new Promise((resolve, reject) => {
    const url = new URL("/", deskUrl);
    request({ hostname: url.hostname, port: url.port, path, headers: { host } }, (response) => {
      let body = "";
      response.setEncoding("utf8");
      response.on("data", (chunk) => {
        body += chunk;
      });
      response.on("end", () => resolve({ status: response.statusCode, headers: new Headers(response.headers), body }));
    })
      .on("error", reject)
      .end();
  });
const entryOf = (pageHtml) => /\/assets\/(cockpit|client|exploration)-[^"]+\.js/.exec(pageHtml)?.[1];
const [deskPage, clientPage, explorationPage, otherExplorationPath] = await Promise.all([
  answerAsHost("desk.pricing.test:8443"),
  answerAsHost("client.pricing.test:8443"),
  answerAsHost("explore.desk.pricing.test:8443"),
  answerAsHost("explore.desk.pricing.test:8443", "/api/positions"),
]);
if (missingScript.status !== 404 || missingScript.headers.get("cache-control") !== "no-store") {
  failures.push("a file of an earlier delivery is not answered 404 without being kept by the browser");
}
failures.push(
  ...missing(deskPage, {
    "content-security-policy": ["script-src 'self';", "frame-src https://explore.desk.pricing.test:8443;"],
  }).map((failure) => `the desk host ${failure}`),
  ...missing(clientPage, { "content-security-policy": ["script-src 'self';", "frame-src 'none';"] }).map(
    (failure) => `the client host ${failure}`,
  ),
  ...missing(explorationPage, explorationHeaders).map((failure) => `the exploration host ${failure}`),
);
if (entryOf(explorationPage.body) !== "exploration") {
  failures.push("the exploration host does not serve the exploration page");
}
if (otherExplorationPath.status !== 404) {
  failures.push("the exploration host answers more than its page and assets");
}
if (entryOf(deskPage.body) !== "cockpit") {
  failures.push("the desk host does not serve the cockpit page");
}
if (entryOf(clientPage.body) !== "client") {
  failures.push("the client host does not serve the client site page");
}
if (failures.length > 0) {
  process.stderr.write(`${failures.join("\n")}\n`);
  process.exit(1);
}
process.stdout.write(`security headers of the desk served by ${deskUrl}: page and ${asset} as expected\n`);
