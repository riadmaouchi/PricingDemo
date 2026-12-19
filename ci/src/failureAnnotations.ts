import { existsSync, readdirSync } from "node:fs";
import { join } from "node:path";

export interface FailureAnnotation {
  file: string;
  line: number;
  title: string;
  message: string;
}

const attributeOf = (element: string, attribute: string) => new RegExp(String.raw`\b${attribute}="([^"]*)"`).exec(element)?.[1];

const xmlText = (text: string) =>
  text.replaceAll("&lt;", "<").replaceAll("&gt;", ">").replaceAll("&quot;", '"').replaceAll("&apos;", "'").replaceAll("&amp;", "&");

const sourceFrame = /in (?:\/workspace\/)?((?:src|tests|benchmarks)\/[^\s:]+\.cs):line (\d+)/;

export function annotationsOfTrx(trx: string): FailureAnnotation[] {
  return [...trx.matchAll(/<UnitTestResult\b([^>]*)>([\s\S]*?)<\/UnitTestResult>/g)].flatMap((match) => {
    const header = match[1] ?? "";
    const body = match[2] ?? "";
    if (attributeOf(header, "outcome") !== "Failed") {
      return [];
    }
    const stackTrace = xmlText(/<StackTrace>([\s\S]*?)<\/StackTrace>/.exec(body)?.[1] ?? "");
    const frame = sourceFrame.exec(stackTrace);
    if (frame === null) {
      return [];
    }
    const message = xmlText(/<Message>([\s\S]*?)<\/Message>/.exec(body)?.[1] ?? "").trim();
    return [{ file: frame[1] ?? "", line: Number(frame[2]), title: xmlText(attributeOf(header, "testName") ?? "failed test"), message: message || "Test failed" }];
  });
}

const escapedData = (value: string) => value.replaceAll("%", "%25").replaceAll("\r", "%0D").replaceAll("\n", "%0A");

const escapedProperty = (value: string) => escapedData(value).replaceAll(":", "%3A").replaceAll(",", "%2C");

export function workflowCommandOf(annotation: FailureAnnotation): string {
  return `::error file=${escapedProperty(annotation.file)},line=${annotation.line},title=${escapedProperty(annotation.title)}::${escapedData(annotation.message)}`;
}

export function trxFilesUnder(directory: string): string[] {
  if (!existsSync(directory)) {
    return [];
  }
  return readdirSync(directory, { withFileTypes: true }).flatMap((entry) => {
    const path = join(directory, entry.name);
    if (entry.isDirectory()) {
      return trxFilesUnder(path);
    }
    return entry.name.endsWith(".trx") ? [path] : [];
  });
}
