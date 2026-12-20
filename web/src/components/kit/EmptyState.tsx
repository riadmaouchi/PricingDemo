import type { ReactNode } from "react";
import "./EmptyState.css";

type EmptyStateProps = {
  title: string;
  hint: string;
  icon?: ReactNode;
  action?: ReactNode;
};

export function EmptyState({ title, hint, icon, action }: Readonly<EmptyStateProps>) {
  return (
    <div className="empty-state">
      {icon && (
        <span className="empty-state-icon" aria-hidden="true">
          {icon}
        </span>
      )}
      <p className="empty-state-title">{title}</p>
      <p className="empty-state-hint">{hint}</p>
      {action && <div className="empty-state-action">{action}</div>}
    </div>
  );
}
