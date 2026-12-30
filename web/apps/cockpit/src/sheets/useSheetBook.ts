import { useCallback, useEffect, useRef, useState } from "react";
import {
  firstSheetName,
  type PricingSheet,
  type PricingSheetStore,
  pricingSheetStorageKey,
  readPricingSheets,
  type SheetRow,
  sheetsToSave,
  withTrailingBlankRow,
} from "./pricingSheet";

const mostUndoableChanges = 100;

const newRowId = () => crypto.randomUUID();

let latestSave: Promise<unknown> = Promise.resolve();

type History = { past: PricingSheet[][]; present: PricingSheet[]; future: PricingSheet[][] };

function openedSheets(sheets: readonly PricingSheet[]): PricingSheet[] {
  const kept = sheets.length === 0 ? [{ name: firstSheetName, rows: [] }] : sheets;
  return kept.map((sheet) => ({ ...sheet, rows: withTrailingBlankRow(sheet.rows, newRowId) }));
}

function sheetsOfThisBrowser(): PricingSheet[] {
  try {
    return readPricingSheets(window.localStorage.getItem(pricingSheetStorageKey));
  } catch {
    return [];
  }
}

function keepInThisBrowser(sheets: readonly PricingSheet[]) {
  try {
    window.localStorage.setItem(pricingSheetStorageKey, JSON.stringify(sheetsToSave(sheets)));
  } catch {
    return;
  }
}

export function useSheetBook(store: PricingSheetStore, saveDelayInMilliseconds: number) {
  const [history, setHistory] = useState<History>(() => ({
    past: [],
    present: openedSheets(sheetsOfThisBrowser()),
    future: [],
  }));
  const [shownIndex, setShownIndex] = useState(0);
  const [isRead, setIsRead] = useState(false);
  const [unreachable, setUnreachable] = useState<"read" | "save" | null>(null);
  const sheets = history.present;
  const unsaved = useRef<PricingSheet[] | null>(null);
  const hasChanged = useRef(false);

  useEffect(() => {
    let isCurrent = true;
    latestSave
      .then(() => store.read())
      .then((saved) => {
        if (isCurrent && saved && !hasChanged.current) {
          setHistory({ past: [], present: openedSheets(saved), future: [] });
        }
      })
      .catch(() => {
        if (isCurrent) {
          setUnreachable("read");
        }
      })
      .finally(() => {
        if (isCurrent) {
          setIsRead(true);
        }
      });
    return () => {
      isCurrent = false;
    };
  }, [store]);

  useEffect(() => {
    if (!hasChanged.current) {
      return;
    }
    keepInThisBrowser(sheets);
    unsaved.current = sheetsToSave(sheets);
    if (!isRead) {
      return;
    }
    const pending = setTimeout(() => {
      const saving = unsaved.current;
      unsaved.current = null;
      if (saving) {
        latestSave = store
          .save(saving)
          .then(() => setUnreachable(null))
          .catch(() => setUnreachable("save"));
      }
    }, saveDelayInMilliseconds);
    return () => clearTimeout(pending);
  }, [sheets, isRead, store, saveDelayInMilliseconds]);

  useEffect(
    () => () => {
      const saving = unsaved.current;
      unsaved.current = null;
      if (saving) {
        latestSave = store.save(saving).catch(() => {});
      }
    },
    [store],
  );

  const change = useCallback((changed: (sheets: PricingSheet[]) => PricingSheet[]) => {
    hasChanged.current = true;
    setHistory(({ past, present }) => ({
      past: [...past, present].slice(-mostUndoableChanges),
      present: openedSheets(changed(present)),
      future: [],
    }));
  }, []);

  const undo = useCallback(() => {
    hasChanged.current = true;
    setHistory((held) => {
      const previous = held.past.at(-1);
      return previous
        ? { past: held.past.slice(0, -1), present: previous, future: [held.present, ...held.future] }
        : held;
    });
  }, []);

  const redo = useCallback(() => {
    hasChanged.current = true;
    setHistory((held) => {
      const [next, ...later] = held.future;
      return next ? { past: [...held.past, held.present], present: next, future: later } : held;
    });
  }, []);

  const index = Math.min(shownIndex, sheets.length - 1);
  const changeRows = useCallback(
    (changed: (rows: SheetRow[]) => SheetRow[]) =>
      change((held) => held.map((sheet, place) => (place === index ? { ...sheet, rows: changed(sheet.rows) } : sheet))),
    [change, index],
  );

  return {
    sheets,
    index,
    show: setShownIndex,
    change,
    changeRows,
    undo,
    redo,
    canUndo: history.past.length > 0,
    canRedo: history.future.length > 0,
    isRead,
    unreachable,
  };
}
