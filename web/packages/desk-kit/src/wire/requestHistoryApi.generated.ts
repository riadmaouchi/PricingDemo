export type components = {
    schemas: {
        ArchivedDecisionResponse: {
            decidedAt: string;
            decidedBy: string;
            kind: string;
            detail: string;
        };
        ArchivedLegResponse: {
            optionId: string;
            underlyingSymbol: string;
            expiryDate: string;
            strike: number;
            right: string;
            ratio: number;
            direction: string;
        };
        ArchivedMarkOutResponse: {
            horizonInMilliseconds: number;
            packageMid: number;
            deskMarkOutPerPackage: number;
            readAt: string;
        };
        ArchivedRequestResponse: {
            requestId: string;
            clientId: string;
            strategyName: string;
            underlyingSymbol: string;
            legs: components["schemas"]["ArchivedLegResponse"][];
            quantity: number;
            requestedAt: string;
            settledAt: string;
            outcome: "Traded" | "Cancelled" | "Expired" | "Rejected";
            tradeId: null | string;
            tradeSide: null | string;
            tradePrice: number | null;
            rejectionReason: null | string;
            decisions: components["schemas"]["ArchivedDecisionResponse"][];
            markOuts: components["schemas"]["ArchivedMarkOutResponse"][];
            lastBid?: number | null;
            lastAsk?: number | null;
        };
        ClientMarkOutResponse: {
            clientId: string;
            horizonInMilliseconds: number;
            trades: number;
            deskMarkOut: number;
        };
        ClientProfitResponse: {
            clientId: string;
            trades: number;
            measuredTrades: number;
            marginAtTrade: number;
            marketMove: number;
            tradedDollarDelta: number;
        };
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
        OwnRequestResponse: {
            requestId: string;
            strategyName: string;
            underlyingSymbol: string;
            legs: components["schemas"]["ArchivedLegResponse"][];
            quantity: number;
            requestedAt: string;
            settledAt: string;
            outcome: "Traded" | "Cancelled" | "Expired" | "Rejected";
            tradeId: null | string;
            tradeSide: null | string;
            tradePrice: number | null;
            rejectionReason: null | string;
            screenMidAtTrade?: number | null;
            tradedAt?: null | string;
        };
    };
    responses: never;
    parameters: never;
    requestBodies: never;
    headers: never;
    pathItems: never;
};
export type ArchivedDecisionResponse = components['schemas']['ArchivedDecisionResponse'];
export type ArchivedLegResponse = components['schemas']['ArchivedLegResponse'];
export type ArchivedMarkOutResponse = components['schemas']['ArchivedMarkOutResponse'];
export type ArchivedRequestResponse = components['schemas']['ArchivedRequestResponse'];
export type ClientMarkOutResponse = components['schemas']['ClientMarkOutResponse'];
export type ClientProfitResponse = components['schemas']['ClientProfitResponse'];
export type HttpValidationProblemDetails = components['schemas']['HttpValidationProblemDetails'];
export type OwnRequestResponse = components['schemas']['OwnRequestResponse'];
