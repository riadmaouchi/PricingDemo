import type { Context, DesktopAgent, Listener } from "@finos/fdc3-standard";
import type { ChainSelection } from "@pricing/desk-kit/chains/useOptionChainStream";
import { useEffect, useRef } from "react";
import { instrumentContext, instrumentOf, listedUnderlyingOf } from "./sharedInstrument";

const viewInstrumentIntent = "ViewInstrument";

type DeskInteropProps = {
  agent: DesktopAgent;
  underlyingSymbol: string;
  onInstrument: (chain: ChainSelection) => void;
  onOpenChain: (chain: ChainSelection) => void;
};

async function openedOrReported(listener: Promise<Listener>): Promise<Listener | null> {
  try {
    return await listener;
  } catch (failure) {
    reportError(failure);
    return null;
  }
}

export function DeskInterop({ agent, underlyingSymbol, onInstrument, onOpenChain }: Readonly<DeskInteropProps>) {
  const symbolKnownToTheDesktop = useRef(underlyingSymbol);
  const shown = useRef({ underlyingSymbol, onInstrument, onOpenChain });

  useEffect(() => {
    shown.current = { underlyingSymbol, onInstrument, onOpenChain };
  }, [underlyingSymbol, onInstrument, onOpenChain]);

  useEffect(() => {
    if (symbolKnownToTheDesktop.current !== underlyingSymbol) {
      symbolKnownToTheDesktop.current = underlyingSymbol;
      agent.broadcast(instrumentOf(underlyingSymbol)).catch(reportError);
    }
  }, [agent, underlyingSymbol]);

  useEffect(() => {
    let isListening = true;
    let latestRequest = 0;
    const underlyingAskedBy = async (context: Context) => {
      latestRequest += 1;
      const request = latestRequest;
      const listed = await listedUnderlyingOf(context);
      return isListening && request === latestRequest ? listed : null;
    };
    const followTheInstrument = async (context: Context) => {
      const asked = await underlyingAskedBy(context);
      if (asked !== null && asked !== shown.current.underlyingSymbol) {
        symbolKnownToTheDesktop.current = asked;
        shown.current.onInstrument({ underlyingSymbol: asked, expiryDate: "" });
      }
    };
    const openTheChain = async (context: Context) => {
      const asked = await underlyingAskedBy(context);
      if (asked !== null) {
        shown.current.onOpenChain({ underlyingSymbol: asked, expiryDate: "" });
      }
    };
    const listeners = [
      agent.addContextListener(instrumentContext, (context) => {
        followTheInstrument(context).catch(reportError);
      }),
      agent.addIntentListener(viewInstrumentIntent, (context) => openTheChain(context)),
    ].map(openedOrReported);
    return () => {
      isListening = false;
      for (const listener of listeners) {
        listener.then((opened) => opened?.unsubscribe()).catch(reportError);
      }
    };
  }, [agent]);

  return null;
}
