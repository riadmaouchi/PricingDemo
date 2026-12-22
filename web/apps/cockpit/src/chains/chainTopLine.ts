import { createContext } from "react";

export const ChainTopLineContext = createContext<{ slot: HTMLElement | null } | null>(null);
