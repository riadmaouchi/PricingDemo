import type { ReactNode } from "react";
import "./ChainTabs.css";

export function ChainTabs({ children }: Readonly<{ children: ReactNode }>) {
  return <div className="chain-tabs">{children}</div>;
}
