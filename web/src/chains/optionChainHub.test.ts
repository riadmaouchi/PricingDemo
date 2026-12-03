import { HttpTransportType } from "@microsoft/signalr";
import { optionChainHubOptions } from "./optionChainHub";

describe("option chain hub connection", () => {
  it("opens the WebSocket directly so any gateway pod can serve it without sticky sessions", () => {
    expect(optionChainHubOptions).toEqual({ skipNegotiation: true, transport: HttpTransportType.WebSockets });
  });
});
