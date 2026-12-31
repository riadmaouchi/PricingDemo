export interface MessageSchema {
  type?: string | string[];
  format?: string;
  $ref?: string;
  enum?: (string | number | null)[];
  properties?: Record<string, MessageSchema>;
  required?: string[];
  items?: MessageSchema;
  additionalProperties?: MessageSchema | boolean;
}

export interface MessageContract {
  message: string;
  delivery: string;
  format: string;
  schema: MessageSchema;
}

export type MessageContracts = Record<string, MessageContract>;

function writtenTypesOf(schema: MessageSchema): string[] {
  if (schema.type !== undefined) {
    return [schema.type].flat();
  }
  return schema.enum === undefined ? [] : ["string"];
}

const typesOf = (schema: MessageSchema): string[] => {
  const types = writtenTypesOf(schema);
  return [...new Set([...types, ...(schema.$ref === undefined ? [] : [schema.$ref]), ...(schema.format === undefined ? [] : [schema.format]), ...(schema.enum?.includes(null) ? ["null"] : [])])].sort((left, right) => left.localeCompare(right));
};

const valuesOf = (schema: MessageSchema) => (schema.enum ?? []).filter((value) => value !== null).map(String);

function breaksBetween(published: MessageSchema, current: MessageSchema, path: string): string[] {
  const [before, after] = [typesOf(published).join(" or "), typesOf(current).join(" or ")];
  if (before !== after) {
    return [`${path} was ${before}, is now ${after}`];
  }
  const breaks: string[] = [];
  const [knownValues, currentValues] = [valuesOf(published), valuesOf(current)];
  breaks.push(
    ...currentValues.filter((value) => !knownValues.includes(value)).map((value) => `${path} may now be ${value}, which the readers in place refuse`),
    ...knownValues.filter((value) => !currentValues.includes(value)).map((value) => `${path} may no longer be ${value}, which messages already sent carry`),
  );
  const [knownFields, currentFields] = [published.properties ?? {}, current.properties ?? {}];
  for (const [name, field] of Object.entries(knownFields)) {
    const kept = currentFields[name];
    breaks.push(...(kept === undefined ? [`${path}.${name} is gone, the readers in place expect it`] : breaksBetween(field, kept, `${path}.${name}`)));
  }
  for (const [name, field] of Object.entries(currentFields)) {
    if (!(name in knownFields) && current.required?.includes(name) && !typesOf(field).includes("null")) {
      breaks.push(`${path}.${name} is new and required, messages already sent have none: give it a default or let it be null`);
    }
  }
  if (published.items !== undefined && current.items !== undefined) {
    breaks.push(...breaksBetween(published.items, current.items, `${path}[]`));
  }
  if (typeof published.additionalProperties === "object" && typeof current.additionalProperties === "object") {
    breaks.push(...breaksBetween(published.additionalProperties, current.additionalProperties, `${path}{}`));
  }
  return breaks;
}

export function messageBreaks(published: MessageContracts, current: MessageContracts): string[] {
  return Object.entries(published).flatMap(([topic, contract]) => {
    const kept = current[topic];
    if (kept === undefined) {
      return [`${topic} is gone, the services in place publish to it or read it`];
    }
    const transport = (["delivery", "format"] as const).filter((setting) => contract[setting] !== kept[setting]).map((setting) => `${topic} was ${contract[setting]}, is now ${kept[setting]}`);
    return [...transport, ...breaksBetween(contract.schema, kept.schema, `${topic} ${contract.message}`)];
  });
}
