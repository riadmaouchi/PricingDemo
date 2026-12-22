import { startDesk } from "@pricing/desk-kit/shell/startDesk";
import { App } from "./App";
import { cockpitMessages } from "./i18n/cockpitMessages";

startDesk(<App />, cockpitMessages);
