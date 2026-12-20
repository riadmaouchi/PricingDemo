import { clientMessages } from "../i18n/clientMessages";
import { connectWithoutSharedWorker } from "../realtime/deskHubConnection";
import { startDesk } from "../shell/startDesk";
import { ClientApp } from "./ClientApp";

connectWithoutSharedWorker();
startDesk(<ClientApp />, clientMessages);
