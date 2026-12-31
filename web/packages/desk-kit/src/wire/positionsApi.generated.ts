export type components = {
    schemas: {
        HttpValidationProblemDetails: {
            type?: null | string;
            title?: null | string;
            status?: number | null;
            detail?: null | string;
            instance?: null | string;
            errors?: {
                [key: string]: string[];
            };
        };
        OptionPositionResponse: {
            optionId: string;
            underlyingSymbol: string;
            expiryDate: string;
            strike: number;
            right: "Call" | "Put";
            netQuantity: number;
            averageOpenPrice: number;
            realizedProfitAndLoss: number;
            tradeCount: number;
            lastTradedAt: null | string;
        };
        UnderlyingResultResponse: {
            underlyingSymbol: string;
            result: number | null;
            optionsMeasured: number;
            optionsNotMeasured: number;
        };
    };
    responses: never;
    parameters: never;
    requestBodies: never;
    headers: never;
    pathItems: never;
};
export type HttpValidationProblemDetails = components['schemas']['HttpValidationProblemDetails'];
export type OptionPositionResponse = components['schemas']['OptionPositionResponse'];
export type UnderlyingResultResponse = components['schemas']['UnderlyingResultResponse'];
