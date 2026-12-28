import "./LedgerFigures.css";

export type LedgerFigure = { label: string; value: string; isWrong?: boolean };

export function LedgerFigures({ figures }: Readonly<{ figures: readonly LedgerFigure[] }>) {
  return (
    <dl className="ledger-figures">
      {figures.map((figure) => (
        <div key={figure.label} data-wrong={figure.isWrong ?? false}>
          <dt>{figure.label}</dt>
          <dd>{figure.value}</dd>
        </div>
      ))}
    </dl>
  );
}
