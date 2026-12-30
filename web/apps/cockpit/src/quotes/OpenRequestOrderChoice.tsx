import { useTranslation } from "react-i18next";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { openRequestOrders } from "./openRequestOrder";
import type { RequestInbox } from "./useRequestInbox";
import "./OpenRequestOrderChoice.css";

addCockpitViewMessages();

type OrderedInbox = Pick<RequestInbox, "openRequestOrder" | "changeOpenRequestOrder" | "openStreams">;

export function OpenRequestOrderChoice({ inbox }: Readonly<{ inbox: OrderedInbox }>) {
  const { t } = useTranslation();
  if (inbox.openStreams.length < 2) {
    return null;
  }
  return (
    <label className="open-request-order">
      {t("openRequestOrder.label")}
      <select
        value={inbox.openRequestOrder}
        onChange={(event) =>
          inbox.changeOpenRequestOrder(openRequestOrders.find((order) => order === event.target.value) ?? "urgency")
        }
      >
        {openRequestOrders.map((order) => (
          <option key={order} value={order}>
            {t(`openRequestOrder.${order}`)}
          </option>
        ))}
      </select>
    </label>
  );
}
