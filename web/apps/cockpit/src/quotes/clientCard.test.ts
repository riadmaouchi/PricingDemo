import { quoteStream } from "@pricing/desk-kit/quotes/quoteStreams.testkit";
import { clientCardOf } from "./clientCard";

describe("client card", () => {
  it("measures how a client trades the prices it asks for, over the requests the blotter shows", () => {
    const streams = [
      quoteStream({ RequestId: "1", ClientId: "client-1", Status: "Accepted", TradeSide: "Buy", Quantity: "2" }),
      quoteStream({ RequestId: "2", ClientId: "client-1", Status: "Accepted", TradeSide: "Sell", Quantity: "1.5" }),
      quoteStream({ RequestId: "3", ClientId: "client-1", Status: "Expired" }),
      quoteStream({ RequestId: "4", ClientId: "client-1", Status: "Cancelled" }),
      quoteStream({ RequestId: "5", ClientId: "client-1", Status: "Rejected" }),
      quoteStream({ RequestId: "6", ClientId: "client-1", Status: "Streaming" }),
      quoteStream({ RequestId: "7", ClientId: "client-2", Status: "Accepted", TradeSide: "Buy", Quantity: "9" }),
    ];

    expect(clientCardOf("client-1", streams)).toEqual({
      clientId: "client-1",
      requests: 6,
      open: 1,
      traded: 2,
      hitRatio: 0.5,
      tradedContracts: 3.5,
      bought: 1,
      sold: 1,
    });
  });

  it("has no hit ratio before the client answered any price", () => {
    const card = clientCardOf("client-1", [quoteStream({ ClientId: "client-1", Status: "Streaming" })]);

    expect([card.hitRatio, card.requests, card.traded]).toEqual([null, 1, 0]);
  });
});
