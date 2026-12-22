import { existsSync, readdirSync, readFileSync } from "node:fs";
import { homedir } from "node:os";
import { join } from "node:path";
import { fileURLToPath } from "node:url";
import babel from "@rolldown/plugin-babel";
import tailwindcss from "@tailwindcss/vite";
import react, { reactCompilerPreset } from "@vitejs/plugin-react";
import type { Plugin } from "vite";
import { defineConfig } from "vitest/config";

const gatewayUrl = process.env.GATEWAY_URL ?? "http://localhost:5080";
const deskPackage = JSON.parse(readFileSync(new URL("./package.json", import.meta.url), "utf8")) as { version: string };
const deskVersion = process.env.DESK_RELEASE === "true" ? deskPackage.version : `${deskPackage.version}-dev`;
const deskSources = ["packages/*/src", "apps/*/src"];
const testsReadingTheBrowser = [
  ...deskSources.map((sources) => `${sources}/**/use*.test.ts`),
  "packages/desk-kit/src/shell/webVitals.test.ts",
  "packages/desk-kit/src/chains/sharedHubConnection.test.ts",
  "apps/cockpit/src/shell/deskShortcuts.test.ts",
];
const deskKit = fileURLToPath(new URL("./packages/desk-kit/src", import.meta.url));
const proxiedToGateway = { target: gatewayUrl, changeOrigin: false, secure: false, xfwd: true };

function developmentCertificate() {
  const certificate = process.env.DESK_HTTPS_CERTIFICATE;
  const key = process.env.DESK_HTTPS_KEY;
  if (certificate && key) {
    return { cert: readFileSync(certificate), key: readFileSync(key) };
  }
  const aspireCertificates = join(homedir(), ".aspire", "dev-certs", "https");
  if (!existsSync(aspireCertificates)) {
    return undefined;
  }
  const certificateFile = readdirSync(aspireCertificates).find((file) => file.endsWith(".crt"));
  const keyFile = certificateFile?.replace(/\.crt$/, ".key");
  if (!certificateFile || !keyFile || !existsSync(join(aspireCertificates, keyFile))) {
    return undefined;
  }
  return {
    cert: readFileSync(join(aspireCertificates, certificateFile)),
    key: readFileSync(join(aspireCertificates, keyFile)),
  };
}

function httpsWithTheDevelopmentCertificate(): { https?: { cert: Buffer; key: Buffer } } {
  const certificate = developmentCertificate();
  return certificate ? { https: certificate } : {};
}

const clientSitePages: Plugin = {
  name: "client-site-pages",
  configureServer(server) {
    server.middlewares.use((request, _response, next) => {
      if (request.method === "GET" && request.headers.accept?.includes("text/html")) {
        request.url = "/client.html";
      }
      next();
    });
  },
};

export default defineConfig({
  plugins: [
    react(),
    babel({ presets: [reactCompilerPreset()] }),
    tailwindcss(),
    ...(process.env.DESK_PAGE === "client" ? [clientSitePages] : []),
  ],
  define: { __DESK_VERSION__: JSON.stringify(deskVersion) },
  resolve: { alias: { "@pricing/desk-kit": deskKit, "@": deskKit } },
  server: {
    port: Number(process.env.DESK_PORT ?? 5173),
    strictPort: true,
    ...httpsWithTheDevelopmentCertificate(),
    proxy: {
      "/api": proxiedToGateway,
      "/bff": proxiedToGateway,
      "/mcp": proxiedToGateway,
      "/.well-known/oauth-protected-resource": proxiedToGateway,
      "/signin-oidc": proxiedToGateway,
      "/signout-callback-oidc": proxiedToGateway,
      "/hubs": { ...proxiedToGateway, ws: true },
    },
  },
  build: {
    target: "es2024",
    manifest: true,
    chunkSizeWarningLimit: 1500,
    rolldownOptions: {
      input: {
        cockpit: fileURLToPath(new URL("./index.html", import.meta.url)),
        client: fileURLToPath(new URL("./client.html", import.meta.url)),
      },
      output: {
        codeSplitting: {
          groups: [
            { name: "react", test: /node_modules[\\/](react|react-dom|scheduler)[\\/]/, priority: 3 },
            { name: "realtime", test: /node_modules[\\/]@microsoft[\\/]signalr/, priority: 2 },
            { name: "grid", test: /node_modules[\\/]ag-grid-(community|react)[\\/]/, priority: 1 },
          ],
        },
      },
    },
  },
  test: {
    globals: true,
    setupFiles: ["./testSetup.ts"],
    exclude: ["e2e/**", "bench/**", "node_modules/**", ".stryker-tmp/**"],
    projects: [
      {
        extends: true,
        test: {
          name: "logic",
          environment: "node",
          include: [
            ...deskSources.map((sources) => `${sources}/**/*.test.ts`),
            "testSetup.test.ts",
            "load/**/*.test.ts",
            "scripts/**/*.test.ts",
          ],
          exclude: testsReadingTheBrowser,
        },
      },
      {
        extends: true,
        test: {
          name: "browser",
          environment: "jsdom",
          include: [
            ...deskSources.map((sources) => `${sources}/**/*.test.tsx`),
            "integration/**/*.test.tsx",
            ...testsReadingTheBrowser,
          ],
        },
      },
    ],
  },
});
