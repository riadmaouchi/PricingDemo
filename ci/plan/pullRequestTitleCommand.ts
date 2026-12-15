import { verdictMessage, verdictOf } from "./pullRequestTitle.ts";

const title = process.env.PULL_REQUEST_TITLE ?? "";
const verdict = verdictOf(title);
console.log(verdictMessage(title, verdict));
process.exitCode = verdict.valid ? 0 : 1;
