import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { ChevronsUpDownIcon, SearchIcon } from "lucide-react";
import { useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { Command, CommandEmpty, CommandGroup, CommandInput, CommandItem, CommandList } from "@/components/ui/command";
import { Popover, PopoverContent, PopoverTrigger } from "@/components/ui/popover";
import { readFromGateway } from "../gateway/gatewayRequests";

const suggestionLimit = 10;
const defaultTypingPauseInMilliseconds = 150;

export function underlyingSuggestionsPath(typedPrefix: string): string {
  const query = new URLSearchParams({ startingWith: typedPrefix.trim().toUpperCase(), limit: String(suggestionLimit) });
  return `/api/instruments/underlyings?${query.toString()}`;
}

function useValueAfterTypingPause(value: string, typingPauseInMilliseconds: number): string {
  const [settledValue, setSettledValue] = useState(value);
  useEffect(() => {
    const timer = window.setTimeout(() => setSettledValue(value), typingPauseInMilliseconds);
    return () => window.clearTimeout(timer);
  }, [value, typingPauseInMilliseconds]);
  return settledValue;
}

type UnderlyingPickerProps = {
  underlyingSymbol: string;
  onPick: (underlyingSymbol: string) => void;
  typingPauseInMilliseconds?: number;
};

export function UnderlyingPicker({
  underlyingSymbol,
  onPick,
  typingPauseInMilliseconds = defaultTypingPauseInMilliseconds,
}: Readonly<UnderlyingPickerProps>) {
  const { t } = useTranslation();
  const [isOpen, setIsOpen] = useState(false);
  const [typedPrefix, setTypedPrefix] = useState("");
  const searchedPrefix = useValueAfterTypingPause(typedPrefix, typingPauseInMilliseconds).trim().toUpperCase();
  const suggestions = useQuery({
    queryKey: ["underlyings", searchedPrefix],
    queryFn: () => readFromGateway<string[]>(underlyingSuggestionsPath(searchedPrefix)),
    enabled: isOpen,
    placeholderData: keepPreviousData,
    staleTime: 60_000,
  });
  const typed = typedPrefix.trim().toUpperCase();
  const [highlightedSymbol, setHighlightedSymbol] = useState("");
  const matchingSymbols = (suggestions.data ?? []).filter((symbol) => symbol.startsWith(typed));
  const shownHighlight = matchingSymbols.includes(highlightedSymbol) ? highlightedSymbol : (matchingSymbols[0] ?? "");

  const changeOpening = (open: boolean) => {
    setIsOpen(open);
    if (!open) {
      setTypedPrefix("");
    }
  };

  const pick = (symbol: string) => {
    changeOpening(false);
    if (symbol !== underlyingSymbol) {
      onPick(symbol);
    }
  };

  return (
    <Popover open={isOpen} onOpenChange={changeOpening}>
      <PopoverTrigger asChild>
        <Button
          variant="outline"
          role="combobox"
          aria-expanded={isOpen}
          aria-label={t("picker.change")}
          className="w-full justify-between font-mono"
        >
          <span className="font-bold tracking-wide">{underlyingSymbol}</span>
          <ChevronsUpDownIcon className="text-muted-foreground" />
        </Button>
      </PopoverTrigger>
      <PopoverContent className="w-64 p-0" align="start">
        <Command
          shouldFilter={false}
          label={t("picker.label")}
          value={shownHighlight}
          onValueChange={setHighlightedSymbol}
        >
          <CommandInput placeholder={t("picker.placeholder")} value={typedPrefix} onValueChange={setTypedPrefix} />
          <CommandList>
            {!suggestions.isFetching && (
              <CommandEmpty>
                <SearchIcon className="mx-auto mb-1 size-4 text-muted-foreground" />
                {t("picker.noMatch", { typed })}
              </CommandEmpty>
            )}
            <CommandGroup>
              {matchingSymbols.map((symbol) => (
                <CommandItem key={symbol} value={symbol} onSelect={() => pick(symbol)} className="font-mono">
                  {symbol.startsWith(typed) && typed.length > 0 ? (
                    <span>
                      <span className="font-bold text-primary">{symbol.slice(0, typed.length)}</span>
                      {symbol.slice(typed.length)}
                    </span>
                  ) : (
                    symbol
                  )}
                </CommandItem>
              ))}
            </CommandGroup>
          </CommandList>
        </Command>
      </PopoverContent>
    </Popover>
  );
}
