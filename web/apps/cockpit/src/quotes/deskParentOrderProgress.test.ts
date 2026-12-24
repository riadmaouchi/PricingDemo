import { deskParentOrderOf } from "./deskParentOrderMessages.testkit";
import {
  allowsParentOrder,
  deskParentOrdersShownOf,
  doneShareOf,
  shownDeskParentOrders,
} from "./deskParentOrderProgress";

describe("desk parent orders", () => {
  it("shows working and paused orders first, then the latest finished ones, at most eight", () => {
    const finished = Array.from({ length: 8 }, (_, index) =>
      deskParentOrderOf({ OrderId: `done-${index}`, State: "Done" }),
    );
    const orders = [
      ...finished.slice(0, 2),
      deskParentOrderOf({ OrderId: "working" }),
      deskParentOrderOf({ OrderId: "paused", State: "Paused" }),
      ...finished.slice(2),
    ];

    expect(deskParentOrdersShownOf(orders).map((order) => order.OrderId)).toEqual([
      "working",
      "paused",
      "done-0",
      "done-1",
      "done-2",
      "done-3",
      "done-4",
      "done-5",
    ]);
    expect(shownDeskParentOrders).toBe(8);
  });

  it("measures the share done, never beyond the whole and nothing without a quantity", () => {
    expect(doneShareOf(deskParentOrderOf({ Quantity: "20", QuantityDone: "5" }))).toBe(0.25);
    expect(doneShareOf(deskParentOrderOf({ Quantity: "20", QuantityDone: "30" }))).toBe(1);
    expect(doneShareOf(deskParentOrderOf({ Quantity: "0", QuantityDone: "0" }))).toBe(0);
  });

  it("allows only the actions the server listed", () => {
    expect(allowsParentOrder(deskParentOrderOf(), "Pause")).toBe(true);
    expect(allowsParentOrder(deskParentOrderOf(), "Resume")).toBe(false);
  });
});
