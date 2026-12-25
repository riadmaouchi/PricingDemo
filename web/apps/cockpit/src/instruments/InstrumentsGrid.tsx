import { isStillTrading } from "@pricing/desk-kit/chains/expiryCalendar";
import { readFromGateway } from "@pricing/desk-kit/gateway/gatewayRequests";
import { type DeskFormatters, useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { type DeskClock, useDeskClock } from "@pricing/desk-kit/shell/deskClock";
import { registerDeskGridModules } from "@pricing/desk-kit/shell/gridModules";
import { deskGridTheme } from "@pricing/desk-kit/shell/gridTheme";
import type { ColDef, IDatasource, IGetRowsParams } from "ag-grid-community";
import { AgGridReact } from "ag-grid-react";
import type { TFunction } from "i18next";
import { CloudOffIcon } from "lucide-react";
import { useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { EmptyState } from "@/components/kit/EmptyState";
import { Button } from "@/components/ui/button";
import {
  ContractPageCursors,
  type OptionContractPage,
  type OptionContractRow,
  optionRightCodes,
} from "./contractPageCursors";

registerDeskGridModules();

const blockSize = 200;

export function referentialColumns(
  t: TFunction,
  formatters: DeskFormatters,
  clock: DeskClock,
): ColDef<OptionContractRow>[] {
  return [
    { field: "symbol", headerName: t("referential.symbol"), flex: 2, cellClass: "cell-symbol" },
    { field: "underlyingSymbol", headerName: t("referential.underlying"), flex: 1 },
    {
      field: "expiryDate",
      headerName: t("referential.expiry"),
      flex: 1,
      valueFormatter: (params) => {
        if (params.value == null) {
          return "";
        }
        return isStillTrading(params.data?.underlyingSymbol ?? "", params.value, clock.now())
          ? params.value
          : `${params.value} · ${t("referential.expired")}`;
      },
      cellClassRules: {
        "cell-expired": (params) =>
          params.value != null && !isStillTrading(params.data?.underlyingSymbol ?? "", params.value, clock.now()),
      },
    },
    {
      field: "right",
      headerName: t("referential.right"),
      flex: 1,
      valueFormatter: (params) => {
        if (params.value === optionRightCodes.call) {
          return t("inspector.call");
        }
        return params.value === optionRightCodes.put ? t("inspector.put") : "";
      },
      cellClassRules: {
        "cell-call": (params) => params.value === optionRightCodes.call,
        "cell-put": (params) => params.value === optionRightCodes.put,
      },
    },
    {
      field: "strike",
      headerName: t("referential.strike"),
      flex: 1,
      type: "rightAligned",
      valueFormatter: (params) => (params.value == null ? "" : formatters.strike.format(params.value)),
    },
  ];
}

function contractPageDatasource(underlyingSymbol: string | null, onUnanswered: () => void): IDatasource {
  const cursors = new ContractPageCursors();
  return {
    getRows: async (params: IGetRowsParams) => {
      const afterSymbol = cursors.cursorFor(params.startRow);
      if (afterSymbol === undefined) {
        params.failCallback();
        return;
      }
      const query = new URLSearchParams({ pageSize: String(blockSize) });
      if (afterSymbol !== null) {
        query.set("afterSymbol", afterSymbol);
      }
      if (underlyingSymbol !== null) {
        query.set("underlyingSymbol", underlyingSymbol);
      }
      try {
        const page = await readFromGateway<OptionContractPage>(`/api/instruments/option-contracts?${query}`);
        params.successCallback(page.contracts, cursors.remember(params.startRow, page));
      } catch {
        params.failCallback();
        onUnanswered();
      }
    },
  };
}

type InstrumentsGridProps = { underlyingSymbol: string | null };

export default function InstrumentsGrid({ underlyingSymbol }: Readonly<InstrumentsGridProps>) {
  const [attempt, setAttempt] = useState(0);
  const [isUnanswered, setIsUnanswered] = useState(false);
  const datasource = useMemo(
    () => contractPageDatasource(underlyingSymbol, () => setIsUnanswered(true)),
    [underlyingSymbol],
  );
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const clock = useDeskClock();
  const columns = useMemo(() => referentialColumns(t, formatters, clock), [t, formatters, clock]);
  return (
    <>
      {isUnanswered && (
        <EmptyState
          tone="error"
          icon={<CloudOffIcon size={18} />}
          title={t("referential.unanswered")}
          hint={t("referential.unansweredHint")}
          action={
            <Button
              size="sm"
              onClick={() => {
                setIsUnanswered(false);
                setAttempt((current) => current + 1);
              }}
            >
              {t("referential.retry")}
            </Button>
          }
        />
      )}
      <AgGridReact<OptionContractRow>
        key={attempt}
        theme={deskGridTheme}
        columnDefs={columns}
        rowModelType="infinite"
        datasource={datasource}
        cacheBlockSize={blockSize}
        maxBlocksInCache={25}
        maxConcurrentDatasourceRequests={2}
        infiniteInitialRowCount={blockSize}
        blockLoadDebounceMillis={80}
        getRowId={(params) => params.data.optionId}
        suppressCellFocus
      />
    </>
  );
}
