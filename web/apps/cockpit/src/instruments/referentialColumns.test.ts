import type { DeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import type { ValueFormatterParams } from "ag-grid-community";
import type { TFunction } from "i18next";
import { describe, expect, it } from "vitest";
import { optionRightCodes } from "./contractPageCursors";
import { referentialColumns } from "./InstrumentsGrid";

const christmasClock = { now: () => Date.UTC(2026, 11, 20) };

const t = ((key: string) => ({ "inspector.call": "Call", "inspector.put": "Put" })[key] ?? key) as unknown as TFunction;
const formatters = { strike: new Intl.NumberFormat("fr-FR") } as unknown as DeskFormatters;

describe("the referential", () => {
  it("names the right of each contract the instruments API sends as a code", () => {
    const right = referentialColumns(t, formatters, christmasClock).find((column) => column.field === "right");
    if (!right) {
      throw new Error("the referential has no right column");
    }
    const formatRight = right.valueFormatter as (params: ValueFormatterParams) => string;
    const label = (value: unknown) => formatRight({ value } as ValueFormatterParams);

    expect([label(optionRightCodes.call), label(optionRightCodes.put), label(undefined)]).toEqual(["Call", "Put", ""]);
    const classes = right.cellClassRules as Record<string, (params: { value: unknown }) => boolean>;
    expect([
      classes["cell-call"]?.({ value: 0 }),
      classes["cell-put"]?.({ value: 1 }),
      classes["cell-call"]?.({ value: 1 }),
    ]).toEqual([true, true, false]);
  });

  it("marks the contracts whose expiry has passed, and only those", () => {
    const afternoonOfTheTwentyEighth = { now: () => Date.UTC(2026, 10, 28, 16, 0) };
    const expiry = referentialColumns(t, formatters, afternoonOfTheTwentyEighth).find(
      (column) => column.field === "expiryDate",
    );
    if (!expiry) {
      throw new Error("the referential has no expiry column");
    }
    const formatExpiry = expiry.valueFormatter as (params: ValueFormatterParams) => string;
    const isExpired = (expiry.cellClassRules as Record<string, (params: { value: unknown }) => boolean>)[
      "cell-expired"
    ];

    expect([
      formatExpiry({ value: "2026-11-28" } as ValueFormatterParams),
      formatExpiry({ value: "2026-11-29" } as ValueFormatterParams),
    ]).toEqual(["2026-11-28 · referential.expired", "2026-11-29"]);
    expect([isExpired?.({ value: "2026-11-27" }), isExpired?.({ value: "2026-12-25" })]).toEqual([true, false]);
  });
});
