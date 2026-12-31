import { spawnSync } from "node:child_process";
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { apisReachedByATrader, conformanceArguments, depthOf, documentAsServedByTheGateway } from "./apiConformance.ts";
import { DeskHttpSession } from "./deskHttpSession.ts";
import { announce, output, repositoryRoot } from "./externalCommands.ts";
import { installedTool } from "./installedTools.ts";
import { sessionCookieOf } from "./platformResilience.ts";

const deskUrl = process.env.DESK_URL;
if (!deskUrl) {
  throw new Error("this command writes random parameters, listings and token movements: set DESK_URL to a platform it may spoil");
}

const schemathesis = installedTool("schemathesis");
const session = new DeskHttpSession();
const documents = mkdtempSync(join(tmpdir(), "api-conformance-"));
try {
  const failed = apisReachedByATrader.filter((api) => {
    output(process.execPath, [join(repositoryRoot, "eng", "smokeTestLocalCommand.ts")], { env: { DESK_URL: deskUrl, COOKIE_JAR: session.cookieJar } });
    const cookie = sessionCookieOf(readFileSync(session.cookieJar, "utf8"));
    const documentPath = join(documents, `${api.document}.json`);
    writeFileSync(documentPath, JSON.stringify(documentAsServedByTheGateway(JSON.parse(readFileSync(join(repositoryRoot, "api", `${api.document}.json`), "utf8")), api, deskUrl)));
    announce(`Answers of ${api.document} against its document`);
    return spawnSync(schemathesis, conformanceArguments(documentPath, api, deskUrl, cookie, depthOf(process.env)), { stdio: "inherit" }).status !== 0;
  });
  if (failed.length > 0) {
    throw new Error(`these APIs answer something their document does not say: ${failed.map(({ document }) => document).join(", ")}`);
  }
} finally {
  session.close();
  rmSync(documents, { recursive: true, force: true });
}
