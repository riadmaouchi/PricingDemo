import "./KeyHint.css";

export function KeyHint({ keys }: Readonly<{ keys: string }>) {
  return (
    <span className="key-hint" aria-hidden="true">
      {keys}
    </span>
  );
}
