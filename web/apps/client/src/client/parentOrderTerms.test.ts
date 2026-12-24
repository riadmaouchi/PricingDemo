import { parentOrderOf } from "./parentOrderMessages.testkit";
import {
  doneShareOf,
  longestParentOrderInMinutes,
  parentOrderDurationOf,
  parentOrdersShownOf,
  quantityStepOf,
  shownParentOrders,
} from "./parentOrderTerms";

describe("parent order terms", () => {
  it("works the quantity in steps of its own precision", () => {
    expect(quantityStepOf("25")).toBe("1");
    expect(quantityStepOf("2.5")).toBe("0.1");
    expect(quantityStepOf("0.05")).toBe("0.01");
    expect(quantityStepOf("1.125")).toBe("0.001");
  });

  it("reads a duration of whole minutes from one minute to a week", () => {
    expect(parentOrderDurationOf(" 60 ")).toBe(60);
    expect(parentOrderDurationOf("1")).toBe(1);
    expect(parentOrderDurationOf(String(longestParentOrderInMinutes))).toBe(10_080);
    expect(parentOrderDurationOf("0")).toBeNull();
    expect(parentOrderDurationOf("10081")).toBeNull();
    expect(parentOrderDurationOf("1.5")).toBeNull();
    expect(parentOrderDurationOf("")).toBeNull();
  });

  it("shows working and paused orders first, then the latest finished ones, at most five", () => {
    const orders = [
      parentOrderOf({ OrderId: "done-1", State: "Done" }),
      parentOrderOf({ OrderId: "working-1" }),
      parentOrderOf({ OrderId: "stopped-1", State: "Stopped" }),
      parentOrderOf({ OrderId: "paused-1", State: "Paused" }),
      parentOrderOf({ OrderId: "expired-1", State: "Expired" }),
      parentOrderOf({ OrderId: "done-2", State: "Done" }),
    ];

    expect(parentOrdersShownOf(orders).map((order) => order.OrderId)).toEqual([
      "working-1",
      "paused-1",
      "done-1",
      "stopped-1",
      "expired-1",
    ]);
    expect(shownParentOrders).toBe(5);
  });

  it("measures the share done, never beyond the whole and nothing without a quantity", () => {
    expect(doneShareOf(parentOrderOf({ Quantity: "20", QuantityDone: "5" }))).toBe(0.25);
    expect(doneShareOf(parentOrderOf({ Quantity: "20", QuantityDone: "25" }))).toBe(1);
    expect(doneShareOf(parentOrderOf({ Quantity: "0", QuantityDone: "0" }))).toBe(0);
  });
});
