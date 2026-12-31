import * as fc from "fast-check";
import { amountToWire, signedAmountToWire } from "./quoteStreams";

const cents = fc.integer({ min: 1, max: 100_000_000_000 });
const languages = fc.constantFrom("fr" as const, "en" as const);
const written = (amountInCents: number, language: "fr" | "en") =>
  new Intl.NumberFormat(language, { minimumFractionDigits: 2 }).format(amountInCents / 100);

describe("amounts typed by a trader or a client", () => {
  it("are read as the amount their own language writes, thousands included", () => {
    fc.assert(
      fc.property(cents, languages, (amount, language) => {
        expect(Number(amountToWire(written(amount, language), language))).toBe(amount / 100);
      }),
    );
  });

  it("keep their sign on a package", () => {
    fc.assert(
      fc.property(cents, languages, (amount, language) => {
        expect(Number(signedAmountToWire(`-${written(amount, language)}`, language))).toBe(-amount / 100);
      }),
    );
  });

  it("are a plain positive decimal or nothing, whatever is typed", () => {
    const typed = fc.oneof(fc.string(), fc.string({ unit: fc.constantFrom(..."0123456789., -+eE") }));

    fc.assert(
      fc.property(typed, languages, (text, language) => {
        const wire = amountToWire(text, language);

        expect(wire === null || (/^\d+(\.\d+)?$/.test(wire) && Number(wire) > 0)).toBe(true);
      }),
    );
  });
});
