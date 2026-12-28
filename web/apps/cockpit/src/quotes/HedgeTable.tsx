import type { ReactNode } from "react";
import "./HedgeTable.css";

type HedgeTableProps = { summary: string; columns: readonly string[]; children: ReactNode };

export function HedgeTable({ summary, columns, children }: Readonly<HedgeTableProps>) {
  return (
    <details className="hedge-table">
      <summary>{summary}</summary>
      <div className="hedge-table-scroll">
        <table>
          <thead>
            <tr>
              {columns.map((column) => (
                <th key={column} scope="col">
                  {column}
                </th>
              ))}
            </tr>
          </thead>
          {children}
        </table>
      </div>
    </details>
  );
}
