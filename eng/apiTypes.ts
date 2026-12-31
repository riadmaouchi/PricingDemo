import openapiTS, { type OpenAPI3, type SchemaObject } from "openapi-typescript";
import ts from "typescript";

export const documentsReadByTheDesk = [
  "instruments-api",
  "market-news-api",
  "positions-api",
  "pricing-parameters-api",
  "quoting-backtester",
  "request-history-api",
  "token-ledger-api",
  "trader-agent-api",
] as const;

export const typesFileOf = (document: string) => `web/packages/desk-kit/src/wire/${document.replace(/-(\w)/g, (_, letter: string) => letter.toUpperCase())}.generated.ts`;

const isWrittenAsNumber = (schema: SchemaObject) => {
  const types = [(schema as { type?: string | string[] }).type ?? []].flat();
  return types.includes("string") && (types.includes("number") || types.includes("integer"));
};

function asNumber(schema: SchemaObject): ts.TypeNode | undefined {
  if (!isWrittenAsNumber(schema)) {
    return undefined;
  }
  const number = ts.factory.createKeywordTypeNode(ts.SyntaxKind.NumberKeyword);
  const isNullable = [(schema as { type?: string | string[] }).type ?? []].flat().includes("null");
  return isNullable ? ts.factory.createUnionTypeNode([number, ts.factory.createLiteralTypeNode(ts.factory.createNull())]) : number;
}

export async function typesOf(document: string): Promise<string> {
  const { openapi, info, components } = JSON.parse(document) as OpenAPI3;
  const nodes = await openapiTS({ openapi, info, components: { schemas: components?.schemas ?? {} }, paths: {} } as OpenAPI3, {
    exportType: true,
    rootTypes: true,
    rootTypesNoSchemaPrefix: true,
    transform: (schema) => asNumber(schema),
  });
  const emptyDeclarations = ["paths", "webhooks", "$defs", "operations"];
  const declarations = nodes.filter((node) => ts.isTypeAliasDeclaration(node) && !emptyDeclarations.includes(node.name.text));
  const printer = ts.createPrinter({ removeComments: true });
  const file = ts.createSourceFile("types.ts", "", ts.ScriptTarget.Latest);
  return `${declarations.map((declaration) => printer.printNode(ts.EmitHint.Unspecified, declaration, file)).join("\n")}\n`;
}
