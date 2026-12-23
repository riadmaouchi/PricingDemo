import "./LoadingState.css";

const lineNames = (lines: number) => Array.from({ length: lines }, (_, line) => `line-${line + 1}`);

export function LoadingState({ label, lines = 3 }: Readonly<{ label: string; lines?: number }>) {
  return (
    <div className="loading-state" role="status" aria-label={label}>
      {lineNames(lines).map((name) => (
        <span key={name} className="loading-state-line" />
      ))}
    </div>
  );
}
