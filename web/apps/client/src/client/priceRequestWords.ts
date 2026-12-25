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

export function readPriceRequest(text: string): ReadRequest {
  const tokens = normalised(text)
    .split(/[\s;/]+/)
    .filter((token) => token.length > 0);
  const request: PriceRequestWords = {
    side: null,
    contracts: null,
    underlying: null,
    expiry: null,
    strike: null,
    right: null,
  };
  const unread: string[] = [];
  let asksForAStrategy = false;
  const isMonthAt = (index: number) => dateOf(tokens[index] ?? "") !== null;
  const consumed = new Set<number>();

  tokens.forEach((token, index) => {
    if (consumed.has(index)) {
      return;
    }
    const side = sideOfWord[token];
    const right = rightOfWord[token];
    const date = dateOf(token);
    const thousands = strikeInThousands.exec(token);
    const withRight = strikeWithRight.exec(token);
    const times = timesContracts.exec(token);
    if (side !== undefined && request.side === null) {
      request.side = side;
    } else if (right !== undefined && request.right === null) {
      request.right = right;
    } else if (strategyWords.has(token)) {
      asksForAStrategy = true;
    } else if (date !== null && request.expiry === null) {
      request.expiry = date;
    } else if (thousands && request.strike === null) {
      request.strike = numberOf(thousands[1] ?? "0") * 1000;
      request.right = request.right ?? (thousands[2] === undefined ? null : (rightOfWord[thousands[2]] ?? null));
    } else if (withRight && request.strike === null) {
      request.strike = Number(withRight[1]);
      request.right = request.right ?? rightOfWord[withRight[2] ?? ""] ?? null;
    } else if (times && request.contracts === null) {
      request.contracts = numberOf(times[1] ?? times[2] ?? "1");
    } else if (plainNumber.test(token)) {
      readNumber(token, index);
    } else if (!contractWords.has(token) && !fillerWords.has(token)) {
      if (symbol.test(token) && request.underlying === null) {
        request.underlying = token.toUpperCase();
      } else {
        unread.push(token);
      }
    }
  });

  function readNumber(token: string, index: number) {
    const value = numberOf(token);
    const expiry = request.expiry;
    const isDay = Number.isInteger(value) && value >= 1 && value <= 31 && token.length <= 2;
    const afterTheMonth = isMonthAt(index - 1) || isMonthAt(index - 2);
    if (contractWords.has(tokens[index + 1] ?? "") && request.contracts === null) {
      request.contracts = value;
    } else if (isDay && isMonthAt(index + 1) && expiry === null) {
      const next = dateOf(tokens[index + 1] ?? "");
      consumed.add(index + 1);
      request.expiry = next === null ? null : { ...next, day: value };
    } else if (
      expiry !== null &&
      afterTheMonth &&
      expiry.year === null &&
      /^\d{4}$/.test(token) &&
      isPlausibleYear(value)
    ) {
      request.expiry = { ...expiry, year: value };
    } else if (expiry !== null && isMonthAt(index - 1) && isDay && expiry.day === null) {
      request.expiry = { ...expiry, day: value };
    } else if (
      expiry !== null &&
      afterTheMonth &&
      expiry.year === null &&
      expiry.day !== null &&
      /^\d{2}$/.test(token)
    ) {
      request.expiry = { ...expiry, year: yearOf(token) };
    } else if (value >= 100 && request.strike === null) {
      request.strike = value;
    } else if (request.contracts === null && request.strike === null) {
      request.contracts = value;
    } else if (request.strike === null) {
      request.strike = value;
    } else {
      unread.push(token);
    }
  }

  const missing: WordsField[] = [];
  if (request.underlying === null) {
    missing.push("underlying");
  }
  if (request.expiry === null) {
    missing.push("expiry");
  }
  if (request.strike === null) {
    missing.push("strike");
  }
  if (request.right === null) {
    missing.push("right");
  }
  return { request, missing, unread, asksForAStrategy };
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
