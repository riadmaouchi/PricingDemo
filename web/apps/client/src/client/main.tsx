import { connectWithoutSharedWorker } from "@pricing/desk-kit/realtime/deskHubConnection";
import { startDesk } from "@pricing/desk-kit/shell/startDesk";
import { ClientApp } from "./ClientApp";

connectWithoutSharedWorker();
startDesk(<ClientApp />);
