import { readFileSync, writeFileSync } from "node:fs";
import { documentsReadByTheDesk, typesFileOf, typesOf } from "./apiTypes.ts";

for (const document of documentsReadByTheDesk) {
  writeFileSync(typesFileOf(document), await typesOf(readFileSync(`api/${document}.json`, "utf8")));
  console.log(`generated ${typesFileOf(document)}`);
}
