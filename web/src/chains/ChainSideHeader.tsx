import type { CustomHeaderGroupProps } from "ag-grid-react";
import { useContext } from "react";
import { ChainGridToolsContext } from "./chainGridTools";
import "./ChainSideHeader.css";

export function ChainSideHeader({ displayName }: Readonly<Pick<CustomHeaderGroupProps, "displayName">>) {
  const tools = useContext(ChainGridToolsContext);
  return (
    <div className="chain-side-header">
      <span className="ag-header-group-text">{displayName}</span>
      {tools}
    </div>
  );
}
