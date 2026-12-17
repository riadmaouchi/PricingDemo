import { App } from "./App";
import { cockpitMessages } from "./i18n/cockpitMessages";
import { startDesk } from "./shell/startDesk";

startDesk(<App />, cockpitMessages);
