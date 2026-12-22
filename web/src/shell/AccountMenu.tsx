import { lazy, Suspense, useState } from "react";
import type { AccountMenuProps } from "./AccountPopover";
import { AccountTrigger } from "./AccountTrigger";

export { initialsOf } from "./AccountTrigger";

const loadAccountPopover = () => import("./AccountPopover");
const AccountPopover = lazy(() => loadAccountPopover().then((module) => ({ default: module.AccountPopover })));

export function AccountMenu(props: Readonly<AccountMenuProps>) {
  const [isWanted, setIsWanted] = useState(false);
  const trigger = <AccountTrigger displayName={props.displayName} label={props.label} />;
  if (!isWanted) {
    return (
      <AccountTrigger
        displayName={props.displayName}
        label={props.label}
        onClick={() => setIsWanted(true)}
        onPointerEnter={() => void loadAccountPopover()}
        onFocus={() => void loadAccountPopover()}
      />
    );
  }
  return (
    <Suspense fallback={trigger}>
      <AccountPopover {...props} />
    </Suspense>
  );
}
