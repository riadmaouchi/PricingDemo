import { isStillTrading } from "@pricing/desk-kit/chains/expiryCalendar";

export type WordsSide = "Buy" | "Sell";
export type WordsRight = "Call" | "Put";
export type WordsExpiry = { month: number; day: number | null; year: number | null };
export type WordsField = "underlying" | "expiry" | "strike" | "right";

export type PriceRequestWords = {
  side: WordsSide | null;
  contracts: number | null;
  underlying: string | null;
  expiry: WordsExpiry | null;
  strike: number | null;
  right: WordsRight | null;
};

export type ReadRequest = {
  request: PriceRequestWords;
  missing: WordsField[];
  unread: string[];
  asksForAStrategy: boolean;
};

const monthOfWord: Record<string, number> = {
  jan: 1,
  janv: 1,
  january: 1,
  janvier: 1,
  feb: 2,
  fev: 2,
  fevr: 2,
  february: 2,
  fevrier: 2,
  mar: 3,
  mars: 3,
  march: 3,
  apr: 4,
  avr: 4,
  april: 4,
  avril: 4,
  may: 5,
  mai: 5,
  jun: 6,
  june: 6,
  juin: 6,
  jul: 7,
  july: 7,
  juil: 7,
  juillet: 7,
  aug: 8,
  august: 8,
  aou: 8,
  aout: 8,
  sep: 9,
  sept: 9,
  september: 9,
  septembre: 9,
  oct: 10,
  october: 10,
  octobre: 10,
  nov: 11,
  november: 11,
  novembre: 11,
  dec: 12,
  december: 12,
  decembre: 12,
};

const sideOfWord: Record<string, WordsSide> = {
  buy: "Buy",
  buys: "Buy",
  buying: "Buy",
  achat: "Buy",
  achete: "Buy",
  acheter: "Buy",
  achetez: "Buy",
  sell: "Sell",
  sells: "Sell",
  selling: "Sell",
  vente: "Sell",
  vend: "Sell",
  vends: "Sell",
  vendre: "Sell",
  vendez: "Sell",
};

const rightOfWord: Record<string, WordsRight> = {
  call: "Call",
  calls: "Call",
  c: "Call",
  put: "Put",
  puts: "Put",
  p: "Put",
};

const strategyWords = new Set([
  "spread",
  "spreads",
  "ecart",
  "straddle",
  "strangle",
  "calendar",
  "calendrier",
  "butterfly",
]);

const contractWords = new Set(["contract", "contracts", "contrat", "contrats", "lot", "lots"]);

const fillerWords = new Set([
  "i",
  "je",
  "j",
  "want",
  "veux",
  "voudrais",
  "would",
  "like",
  "to",
  "a",
  "an",
  "the",
  "of",
  "on",
  "at",
  "le",
  "la",
  "les",
  "de",
  "des",
  "du",
  "sur",
  "un",
  "une",
  "strike",
  "expiry",
  "echeance",
  "option",
  "options",
  "please",
  "svp",
  "x",
]);

const groupedThousands = /(?<![\d.,])\d{1,3}(?:[\s\u00a0\u202f,]\d{3})+(?![\d.,])/g;
const thousandsSeparator = /[\s\u00a0\u202f,]/g;
const accents = /[\u0300-\u036f]/g;
const strikeInThousands = /^(\d+(?:[.,]\d+)?)k([cp])?$/;
const strikeWithRight = /^(\d{3,})([cp])$/;
const timesContracts = /^(?:x(\d+(?:[.,]\d+)?)|(\d+(?:[.,]\d+)?)x)$/;
const isoDate = /^(\d{4})-(\d{2})-(\d{2})$/;
const compactDate = /^(\d{1,2})?([a-z]+)(\d{2}|\d{4})?$/;
const plainNumber = /^\d+(?:[.,]\d+)?$/;
const symbol = /^[a-z]{2,6}$/;

const venueSymbol = /\b([a-z]{2,6})-(\d{1,2}[a-z]{3}\d{2})-(\d+(?:[.,]\d+)?)-([cp])\b/g;

function normalised(text: string): string {
  return text
    .normalize("NFD")
    .replaceAll(accents, "")
    .toLowerCase()
    .replaceAll(/[’']/g, " ")
    .replaceAll(venueSymbol, "$1 $2 $3 $4")
    .replaceAll(/\.(?!\d)/g, " ")
    .replaceAll(groupedThousands, (digits) => digits.replaceAll(thousandsSeparator, ""))
    .replaceAll(/,(?!\d)|(?<!\d),/g, " ");
}

const numberOf = (text: string) => Number(text.replace(",", "."));

const isPlausibleYear = (year: number) => year >= 2020 && year <= 2040;

const yearOf = (digits: string) => (digits.length === 2 ? 2000 + Number(digits) : Number(digits));

function dateOf(token: string): WordsExpiry | null {
  const iso = isoDate.exec(token);
  if (iso) {
    return { month: Number(iso[2]), day: Number(iso[3]), year: Number(iso[1]) };
  }
  const compact = compactDate.exec(token);
  const month = compact ? monthOfWord[compact[2] ?? ""] : undefined;
  if (!compact || month === undefined) {
    return null;
  }
  const day = compact[1] === undefined ? null : Number(compact[1]);
  const year = compact[3] === undefined ? null : yearOf(compact[3]);
  return { month, day, year };
}

type Reading = {
  tokens: readonly string[];
  request: PriceRequestWords;
  asksForAStrategy: boolean;
  alreadyRead: Set<number>;
  monthReadAt: number | null;
};

type ReadToken = (reading: Reading, token: string, index: number) => boolean;

const dateAt = ({ tokens }: Reading, index: number) => dateOf(tokens[index] ?? "");

const isAnotherDateAt = (reading: Reading, index: number) =>
  index !== reading.monthReadAt && dateAt(reading, index) !== null;

const isDayOfAMonth = (token: string) => /^\d{1,2}$/.test(token) && Number(token) >= 1 && Number(token) <= 31;

const isYear = (token: string) => /^\d{4}$/.test(token) && isPlausibleYear(Number(token));

const isDayOfTheMonthRead = ({ monthReadAt, request }: Reading, token: string, index: number) =>
  index - 1 === monthReadAt && request.expiry?.day === null && isDayOfAMonth(token);

const isYearOfADate = (token: string) => /^\d{2}$/.test(token) || isYear(token);

const numbersOfAnotherDate = (reading: Reading, index: number): number[] => {
  const date = isAnotherDateAt(reading, index) ? dateAt(reading, index) : null;
  if (date === null) {
    return [];
  }
  const tokenAt = (position: number) => reading.tokens[position] ?? "";
  const mayHaveItsDayBefore = date.day === null && isDayOfAMonth(tokenAt(index - 1));
  const mayHaveItsDayAfter = date.day === null && isDayOfAMonth(tokenAt(index + 1));
  const yearAt = mayHaveItsDayAfter ? index + 2 : index + 1;
  return [
    ...(mayHaveItsDayBefore ? [index - 1] : []),
    ...(mayHaveItsDayAfter ? [index + 1] : []),
    ...(date.year === null && isYearOfADate(tokenAt(yearAt)) ? [yearAt] : []),
  ];
};

const isPartOfAnotherDate = (reading: Reading, token: string, index: number) =>
  reading.monthReadAt !== null &&
  !isDayOfTheMonthRead(reading, token, index) &&
  [index - 2, index - 1, index + 1].some((position) => numbersOfAnotherDate(reading, position).includes(index));

const readSide: ReadToken = ({ request }, token) => {
  const side = sideOfWord[token];
  if (side === undefined || request.side !== null) {
    return false;
  }
  request.side = side;
  return true;
};

const readRight: ReadToken = ({ request }, token) => {
  const right = rightOfWord[token];
  if (right === undefined || request.right !== null) {
    return false;
  }
  request.right = right;
  return true;
};

const readStrategy: ReadToken = (reading, token) => {
  const isAStrategy = strategyWords.has(token);
  reading.asksForAStrategy ||= isAStrategy;
  return isAStrategy;
};

const readDate: ReadToken = (reading, token, index) => {
  const date = dateOf(token);
  if (date === null || reading.request.expiry !== null) {
    return false;
  }
  reading.request.expiry = date;
  reading.monthReadAt = index;
  return true;
};

const readStrikeInLetters: ReadToken = ({ request }, token) => {
  const thousands = strikeInThousands.exec(token);
  const [, digits, right] = thousands ?? strikeWithRight.exec(token) ?? [];
  if (digits === undefined || request.strike !== null) {
    return false;
  }
  request.strike = numberOf(digits) * (thousands ? 1000 : 1);
  request.right ??= rightOfWord[right ?? ""] ?? null;
  return true;
};

const readTimes: ReadToken = ({ request }, token) => {
  const times = timesContracts.exec(token);
  if (!times || request.contracts !== null) {
    return false;
  }
  request.contracts = numberOf(times[1] ?? times[2] ?? "1");
  return true;
};

const countsContracts = ({ tokens }: Reading, index: number) => contractWords.has(tokens[index + 1] ?? "");

const readContracts: ReadToken = (reading, token, index) => {
  if (reading.request.contracts !== null || !countsContracts(reading, index)) {
    return false;
  }
  reading.request.contracts = numberOf(token);
  return true;
};

const readNamedStrike: ReadToken = ({ request, tokens }, token, index) => {
  if (request.strike !== null || tokens[index - 1] !== "strike") {
    return false;
  }
  request.strike = numberOf(token);
  return true;
};

const readDayBeforeItsMonth: ReadToken = (reading, token, index) => {
  const month = dateAt(reading, index + 1);
  if (month === null || month.day !== null || reading.request.expiry !== null || !isDayOfAMonth(token)) {
    return false;
  }
  reading.alreadyRead.add(index + 1);
  reading.monthReadAt = index + 1;
  reading.request.expiry = { ...month, day: Number(token) };
  return true;
};

const readRestOfTheDate: ReadToken = (reading, token, index) => {
  const { expiry } = reading.request;
  const wordsSinceTheMonth = index - (reading.monthReadAt ?? index);
  const isBesideTheMonth = wordsSinceTheMonth === 1 || wordsSinceTheMonth === 2;
  if (expiry === null || !isBesideTheMonth || isPartOfAnotherDate(reading, token, index)) {
    return false;
  }
  if (expiry.year === null && isYear(token)) {
    reading.request.expiry = { ...expiry, year: Number(token) };
    return true;
  }
  if (expiry.day === null && wordsSinceTheMonth === 1 && isDayOfAMonth(token)) {
    reading.request.expiry = { ...expiry, day: Number(token) };
    return true;
  }
  if (expiry.year === null && expiry.day !== null && /^\d{2}$/.test(token)) {
    reading.request.expiry = { ...expiry, year: yearOf(token) };
    return true;
  }
  return false;
};

const readBareNumber: ReadToken = (reading, token, index) => {
  const { request } = reading;
  if (request.strike !== null || countsContracts(reading, index) || isPartOfAnotherDate(reading, token, index)) {
    return false;
  }
  const value = numberOf(token);
  if (value >= 100 || request.contracts !== null) {
    request.strike = value;
  } else {
    request.contracts = value;
  }
  return true;
};

const numberReaders = [readNamedStrike, readContracts, readDayBeforeItsMonth, readRestOfTheDate, readBareNumber];

const readNumber: ReadToken = (reading, token, index) =>
  plainNumber.test(token) && numberReaders.some((read) => read(reading, token, index));

const readFiller: ReadToken = (_, token) => contractWords.has(token) || fillerWords.has(token);

const saysSomethingElse = (token: string) =>
  sideOfWord[token] !== undefined || rightOfWord[token] !== undefined || dateOf(token) !== null;

const readUnderlying: ReadToken = ({ request }, token) => {
  if (request.underlying !== null || !symbol.test(token) || saysSomethingElse(token)) {
    return false;
  }
  request.underlying = token.toUpperCase();
  return true;
};

const tokenReaders = [
  readSide,
  readRight,
  readStrategy,
  readDate,
  readStrikeInLetters,
  readTimes,
  readNumber,
  readFiller,
  readUnderlying,
];

const requiredFields: readonly WordsField[] = ["underlying", "expiry", "strike", "right"];

export function readPriceRequest(text: string): ReadRequest {
  const tokens = normalised(text)
    .split(/[\s;/]+/)
    .filter((token) => token.length > 0);
  const reading: Reading = {
    tokens,
    request: { side: null, contracts: null, underlying: null, expiry: null, strike: null, right: null },
    asksForAStrategy: false,
    alreadyRead: new Set(),
    monthReadAt: null,
  };
  const unread = tokens.filter(
    (token, index) => !reading.alreadyRead.has(index) && !tokenReaders.some((read) => read(reading, token, index)),
  );
  const { request, asksForAStrategy } = reading;
  return { request, missing: requiredFields.filter((field) => request[field] === null), unread, asksForAStrategy };
}

export function listedExpiryOf(
  underlyingSymbol: string,
  expiry: WordsExpiry,
  listedExpiries: readonly string[],
  nowUnixMilliseconds: number,
): string | null {
  return (
    listedExpiries
      .filter((listed) => isStillTrading(underlyingSymbol, listed, nowUnixMilliseconds))
      .filter((listed) => {
        const [year, month, day] = listed.split("-").map(Number);
        return (
          month === expiry.month &&
          (expiry.day === null || day === expiry.day) &&
          (expiry.year === null || year === expiry.year)
        );
      })
      .sort((left, right) => left.localeCompare(right))[0] ?? null
  );
}

export function nearestListedStrikesOf(strike: number, listedStrikes: readonly number[], count = 2): number[] {
  return [...listedStrikes]
    .sort((left, right) => Math.abs(left - strike) - Math.abs(right - strike) || left - right)
    .slice(0, count)
    .sort((left, right) => left - right);
}
