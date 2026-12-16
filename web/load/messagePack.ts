export type PackedValue =
  null | boolean | number | string | Uint8Array | PackedValue[] | { [key: string]: PackedValue };

class Writer {
  private readonly bytes: number[] = [];

  byte(value: number) {
    this.bytes.push(value & 0xff);
  }

  bigEndian(value: number, byteCount: number) {
    for (let shift = (byteCount - 1) * 8; shift >= 0; shift -= 8) {
      this.byte(Math.floor(value / 2 ** shift));
    }
  }

  all(values: Iterable<number>) {
    for (const value of values) {
      this.byte(value);
    }
  }

  result(): Uint8Array {
    return Uint8Array.from(this.bytes);
  }
}

export function utf8Of(text: string): Uint8Array {
  const bytes: number[] = [];
  for (const character of text) {
    const code = character.codePointAt(0) ?? 0;
    if (code < 0x80) {
      bytes.push(code);
    } else if (code < 0x800) {
      bytes.push(0xc0 | (code >> 6), 0x80 | (code & 0x3f));
    } else if (code < 0x10000) {
      bytes.push(0xe0 | (code >> 12), 0x80 | ((code >> 6) & 0x3f), 0x80 | (code & 0x3f));
    } else {
      bytes.push(0xf0 | (code >> 18), 0x80 | ((code >> 12) & 0x3f), 0x80 | ((code >> 6) & 0x3f), 0x80 | (code & 0x3f));
    }
  }
  return Uint8Array.from(bytes);
}

export function textOf(bytes: Uint8Array): string {
  const codes: number[] = [];
  let index = 0;
  while (index < bytes.length) {
    const first = bytes[index] ?? 0;
    const continuation = (offset: number) => (bytes[index + offset] ?? 0) & 0x3f;
    if (first < 0x80) {
      codes.push(first);
      index += 1;
    } else if (first < 0xe0) {
      codes.push(((first & 0x1f) << 6) | continuation(1));
      index += 2;
    } else if (first < 0xf0) {
      codes.push(((first & 0x0f) << 12) | (continuation(1) << 6) | continuation(2));
      index += 3;
    } else {
      codes.push(((first & 0x07) << 18) | (continuation(1) << 12) | (continuation(2) << 6) | continuation(3));
      index += 4;
    }
  }
  return codes.map((code) => String.fromCodePoint(code)).join("");
}

function writeLength(
  writer: Writer,
  length: number,
  short: number,
  shortLimit: number,
  formats: [number, number, number],
) {
  if (length < shortLimit) {
    writer.byte(short | length);
  } else if (length < 0x10000) {
    writer.byte(formats[1]);
    writer.bigEndian(length, 2);
  } else {
    writer.byte(formats[2]);
    writer.bigEndian(length, 4);
  }
}

function unsignedByteCountOf(value: number): 1 | 2 | 4 {
  if (value < 0x100) {
    return 1;
  }
  return value < 0x10000 ? 2 : 4;
}

function writeNumber(writer: Writer, value: number) {
  if (!Number.isInteger(value) || value > 0xffffffff || value < -0x80000000) {
    const view = new DataView(new ArrayBuffer(8));
    view.setFloat64(0, value);
    writer.byte(0xcb);
    writer.all(new Uint8Array(view.buffer));
  } else if (value >= 0 && value < 0x80) {
    writer.byte(value);
  } else if (value >= 0) {
    const byteCount = unsignedByteCountOf(value);
    writer.byte({ 1: 0xcc, 2: 0xcd, 4: 0xce }[byteCount] ?? 0xce);
    writer.bigEndian(value, byteCount);
  } else if (value >= -32) {
    writer.byte(0xe0 | (value + 32));
  } else {
    const view = new DataView(new ArrayBuffer(4));
    view.setInt32(0, value);
    writer.byte(0xd2);
    writer.all(new Uint8Array(view.buffer));
  }
}

function writeText(writer: Writer, value: string) {
  const bytes = utf8Of(value);
  if (bytes.length < 32) {
    writer.byte(0xa0 | bytes.length);
  } else if (bytes.length < 0x100) {
    writer.byte(0xd9);
    writer.byte(bytes.length);
  } else {
    writeLength(writer, bytes.length, 0, 0, [0, 0xda, 0xdb]);
  }
  writer.all(bytes);
}

export function describedValue(value: unknown): string {
  if (typeof value === "string") {
    return value;
  }
  if (typeof value === "number" || typeof value === "boolean" || typeof value === "bigint") {
    return `${value}`;
  }
  return value instanceof Error ? value.message : (JSON.stringify(value) ?? "undefined");
}

function write(writer: Writer, value: PackedValue) {
  if (value === null) {
    writer.byte(0xc0);
  } else if (typeof value === "boolean") {
    writer.byte(value ? 0xc3 : 0xc2);
  } else if (typeof value === "number") {
    writeNumber(writer, value);
  } else if (typeof value === "string") {
    writeText(writer, value);
  } else if (value instanceof Uint8Array) {
    writeLength(writer, value.length, 0, 0, [0, 0xc5, 0xc6]);
    writer.all(value);
  } else if (Array.isArray(value)) {
    writeLength(writer, value.length, 0x90, 16, [0, 0xdc, 0xdd]);
    for (const item of value) {
      write(writer, item);
    }
  } else {
    const entries = Object.entries(value);
    writeLength(writer, entries.length, 0x80, 16, [0, 0xde, 0xdf]);
    for (const [key, item] of entries) {
      write(writer, key);
      write(writer, item);
    }
  }
}

export function pack(value: PackedValue): Uint8Array {
  const writer = new Writer();
  write(writer, value);
  return writer.result();
}

class Reader {
  offset = 0;
  private readonly view: DataView;

  constructor(
    private readonly bytes: Uint8Array,
    readonly skippedKeys: ReadonlySet<string>,
  ) {
    this.view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
  }

  advance(byteCount: number): number {
    const at = this.offset;
    this.offset += byteCount;
    return at;
  }

  uint(byteCount: number): number {
    const at = this.advance(byteCount);
    let value = 0;
    for (let index = 0; index < byteCount; index++) {
      value = value * 256 + (this.bytes[at + index] ?? 0);
    }
    return value;
  }

  int(byteCount: number): number {
    const at = this.advance(byteCount);
    if (byteCount === 1) return this.view.getInt8(at);
    if (byteCount === 2) return this.view.getInt16(at);
    if (byteCount === 4) return this.view.getInt32(at);
    return Number(this.view.getBigInt64(at));
  }

  float(byteCount: number): number {
    const at = this.advance(byteCount);
    return byteCount === 4 ? this.view.getFloat32(at) : this.view.getFloat64(at);
  }

  slice(byteCount: number): Uint8Array {
    const at = this.advance(byteCount);
    return this.bytes.subarray(at, at + byteCount);
  }
}

function readArray(reader: Reader, length: number): PackedValue[] {
  return Array.from({ length }, () => read(reader));
}

function readMap(reader: Reader, length: number): { [key: string]: PackedValue } {
  const map: { [key: string]: PackedValue } = {};
  for (let index = 0; index < length; index++) {
    const key = String(read(reader));
    if (reader.skippedKeys.has(key)) {
      skip(reader);
    } else {
      map[key] = read(reader);
    }
  }
  return map;
}

const fixedSizes: Record<number, number> = {
  202: 4,
  203: 8,
  204: 1,
  205: 2,
  206: 4,
  207: 8,
  208: 1,
  209: 2,
  210: 4,
  211: 8,
  212: 2,
  213: 3,
  214: 5,
  215: 9,
  216: 17,
};
const sizedPayloads: Record<number, [lengthBytes: number, extra: number]> = {
  196: [1, 0],
  197: [2, 0],
  198: [4, 0],
  199: [1, 1],
  200: [2, 1],
  201: [4, 1],
  217: [1, 0],
  218: [2, 0],
  219: [4, 0],
};

function skipValues(reader: Reader, count: number) {
  for (let index = 0; index < count; index++) {
    skip(reader);
  }
}

function skip(reader: Reader) {
  const format = reader.uint(1);
  if (format < 0x80 || format >= 0xe0 || format === 0xc0 || format === 0xc2 || format === 0xc3) return;
  if (format < 0x90) return skipValues(reader, (format & 0x0f) * 2);
  if (format < 0xa0) return skipValues(reader, format & 0x0f);
  if (format < 0xc0) {
    reader.advance(format & 0x1f);
    return;
  }
  const fixed = fixedSizes[format];
  if (fixed !== undefined) {
    reader.advance(fixed);
    return;
  }
  const sized = sizedPayloads[format];
  if (sized !== undefined) {
    reader.advance(reader.uint(sized[0]) + sized[1]);
    return;
  }
  if (format === 0xdc || format === 0xdd) return skipValues(reader, reader.uint(format === 0xdc ? 2 : 4));
  if (format === 0xde || format === 0xdf) return skipValues(reader, reader.uint(format === 0xde ? 2 : 4) * 2);
  throw new Error(`MessagePack format 0x${format.toString(16)} is not used by the desk hubs`);
}

const formatReaders: Readonly<Record<number, (reader: Reader) => PackedValue>> = {
  192: () => null,
  194: () => false,
  195: () => true,
  196: (reader) => reader.slice(reader.uint(1)),
  197: (reader) => reader.slice(reader.uint(2)),
  198: (reader) => reader.slice(reader.uint(4)),
  199: (reader) => reader.slice(reader.uint(1) + 1),
  200: (reader) => reader.slice(reader.uint(2) + 1),
  201: (reader) => reader.slice(reader.uint(4) + 1),
  202: (reader) => reader.float(4),
  203: (reader) => reader.float(8),
  204: (reader) => reader.uint(1),
  205: (reader) => reader.uint(2),
  206: (reader) => reader.uint(4),
  207: (reader) => reader.uint(8),
  208: (reader) => reader.int(1),
  209: (reader) => reader.int(2),
  210: (reader) => reader.int(4),
  211: (reader) => reader.int(8),
  212: (reader) => reader.slice(2),
  213: (reader) => reader.slice(3),
  214: (reader) => reader.slice(5),
  215: (reader) => reader.slice(9),
  216: (reader) => reader.slice(17),
  217: (reader) => textOf(reader.slice(reader.uint(1))),
  218: (reader) => textOf(reader.slice(reader.uint(2))),
  219: (reader) => textOf(reader.slice(reader.uint(4))),
  220: (reader) => readArray(reader, reader.uint(2)),
  221: (reader) => readArray(reader, reader.uint(4)),
  222: (reader) => readMap(reader, reader.uint(2)),
  223: (reader) => readMap(reader, reader.uint(4)),
};

function read(reader: Reader): PackedValue {
  const format = reader.uint(1);
  if (format < 0x80) return format;
  if (format < 0x90) return readMap(reader, format & 0x0f);
  if (format < 0xa0) return readArray(reader, format & 0x0f);
  if (format < 0xc0) return textOf(reader.slice(format & 0x1f));
  if (format >= 0xe0) return format - 0x100;
  const readFormat = formatReaders[format];
  if (readFormat === undefined) {
    throw new Error(`MessagePack format 0x${format.toString(16)} is not used by the desk hubs`);
  }
  return readFormat(reader);
}

export function unpack(bytes: Uint8Array, skippedKeys: ReadonlySet<string> = new Set()): PackedValue {
  return read(new Reader(bytes, skippedKeys));
}

export function framed(message: Uint8Array): Uint8Array {
  const writer = new Writer();
  let length = message.length;
  do {
    let group = length & 0x7f;
    length = Math.floor(length / 128);
    if (length > 0) {
      group |= 0x80;
    }
    writer.byte(group);
  } while (length > 0);
  writer.all(message);
  return writer.result();
}

export function messagesOf(frame: Uint8Array): Uint8Array[] {
  const messages: Uint8Array[] = [];
  let offset = 0;
  while (offset < frame.length) {
    let length = 0;
    let shift = 1;
    let group: number;
    do {
      group = frame[offset] ?? 0;
      length += (group & 0x7f) * shift;
      shift *= 128;
      offset += 1;
    } while (group & 0x80);
    messages.push(frame.subarray(offset, offset + length));
    offset += length;
  }
  return messages;
}
