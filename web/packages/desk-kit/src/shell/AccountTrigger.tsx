import type { ComponentPropsWithRef } from "react";
import "./AccountMenu.css";

export function initialsOf(displayName: string): string {
  return (
    displayName
      .split(/\s+/)
      .map((part) => part[0] ?? "")
      .join("")
      .slice(0, 2)
      .toUpperCase() || "?"
  );
}

type AccountTriggerProps = ComponentPropsWithRef<"button"> & {
  displayName: string;
  label: string;
};

export function AccountTrigger({ displayName, label, ...button }: Readonly<AccountTriggerProps>) {
  return (
    <button type="button" className="account-trigger" aria-label={label} {...button}>
      <span className="account-avatar" aria-hidden="true" data-initials={initialsOf(displayName)} />
      <span className="account-name">{displayName}</span>
    </button>
  );
}
