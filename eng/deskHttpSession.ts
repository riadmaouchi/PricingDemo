import { mkdtempSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { output } from "./externalCommands.ts";

export class DeskHttpSession {
  readonly cookieJar: string;
  private readonly temporaryDirectory: string | undefined;

  constructor(cookieJar?: string) {
    this.temporaryDirectory = cookieJar ? undefined : mkdtempSync(join(tmpdir(), "desk-session-"));
    this.cookieJar = cookieJar ?? join(this.temporaryDirectory ?? tmpdir(), "cookies");
  }

  call(...args: string[]): string {
    return output("curl", ["-sk", "--cookie", this.cookieJar, "--cookie-jar", this.cookieJar, "--max-time", "30", ...args]);
  }

  status(...args: string[]): string {
    return this.call("-o", "/dev/null", "-w", "%{http_code}", ...args);
  }

  close(): void {
    if (this.temporaryDirectory) {
      rmSync(this.temporaryDirectory, { recursive: true, force: true });
    }
  }
}
