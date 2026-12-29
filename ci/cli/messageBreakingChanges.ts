import { existsSync, readFileSync } from "node:fs";
import { type MessageContracts, messageBreaks } from "../src/messageContracts.ts";

const [baseline = "/baseline/messages.json", current = "/current/messages.json"] = process.argv.slice(2);
const read = (path: string): MessageContracts => (existsSync(path) ? JSON.parse(readFileSync(path, "utf8")) : {});
const [published, proposed] = [read(baseline), read(current)];
const breaks = messageBreaks(published, proposed);
console.log(breaks.length === 0 ? `${Object.keys(proposed).length} message contracts, none breaks the ${Object.keys(published).length} published` : breaks.join("\n"));
process.exitCode = breaks.length === 0 ? 0 : 1;
