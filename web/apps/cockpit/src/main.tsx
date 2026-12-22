import { startDesk } from "@pricing/desk-kit/shell/startDesk";
import { BrowserRouter } from "react-router";
import { App } from "./App";
import { cockpitMessages } from "./i18n/cockpitMessages";

startDesk(
  <BrowserRouter>
    <App />
  </BrowserRouter>,
  cockpitMessages,
);
