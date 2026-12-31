export type components = {
    schemas: {
        ComparedHedgeResponse: {
            strategy: string;
            participationRate: number;
            followsVolumeProfile: boolean;
            refusal: null | string;
            state: null | string;
            filled: number;
            averagePrice: number | null;
            slippageAgainstArrival: number | null;
            slippageAgainstTimeWeightedPrice: number | null;
            slippageAgainstVolumeWeightedPrice: number | null;
            remaining: components["schemas"]["RemainingHedgeResponse"][];
        };
        ComparedQuotingRulesResponse: {
            trades: number;
            hitRatio: number | null;
            refusedHits: number;
            partialFills: number;
            edgeInDollars: number;
            markOuts: components["schemas"]["HorizonMarkOutResponse"][];
            peakDollarDelta: number;
            peakVegaPerVolatilityPoint: number;
            riskRefusals: {
                [key: string]: number;
            };
        };
        HedgeComparisonRequest: {
            underlyingSymbol: null | string;
            side: null | string;
            units: number;
            startsAt: string;
            endsAt: string;
            settings: null | components["schemas"]["HedgeSettingRequest"][];
            sliceSeconds: number;
            limitPrice?: number | null;
        };
        HedgeComparisonResponse: {
            underlyingSymbol: string;
            marketSamples: number;
            arrivalPrice: number | null;
            periodTimeWeightedPrice: number | null;
            periodVolumeWeightedPrice: number | null;
            periodTradedVolume: number;
            hedges: components["schemas"]["ComparedHedgeResponse"][];
        };
        HedgeSettingRequest: {
            strategy: null | string;
            participationRate: number;
        };
        HorizonMarkOutResponse: {
            horizonInMilliseconds: number;
            dollars: number;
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
        ProblemDetails: {
            type?: null | string;
            title?: null | string;
            status?: number | null;
            detail?: null | string;
            instance?: null | string;
        };
        QuotingRuleRequest: {
            halfSpreadInTicks: number;
            skewInTicks: number;
            minimumQuantity: number;
            minimumEdgeInTicks: number;
            minimumAbsoluteDelta?: number | null;
            maximumAbsoluteDelta?: number | null;
            clientTier?: null | string;
            maximumInventorySkewInTicks: number;
            maximumVegaSkewInTicks: number;
            underlyingSymbol?: null | string;
        };
        QuotingRulesComparisonRequest: {
            underlyingSymbol: null | string;
            from: string;
            before: string;
            settings: null | components["schemas"]["QuotingRulesSettingRequest"][];
            clientTiers?: null | {
                [key: string]: string;
            };
            clientReactionMilliseconds: number;
        };
        QuotingRulesComparisonResponse: {
            underlyingSymbol: string;
            recordedRequests: number;
            withoutATrade: number;
            withoutAMarket: number;
            replayedRequests: number;
            settings: components["schemas"]["ComparedQuotingRulesResponse"][];
        };
        QuotingRulesSettingRequest: {
            rules: null | components["schemas"]["QuotingRuleRequest"][];
        };
        QuotingRulesStudyRequest: {
            underlyingSymbol: null | string;
            firstDay: string;
            lastDay: string;
            settings: null | components["schemas"]["QuotingRulesSettingRequest"][];
            clientTiers?: null | {
                [key: string]: string;
            };
            clientReactionMilliseconds: number;
        };
        QuotingRulesStudyResponse: {
            id: string;
            underlyingSymbol: string;
            askedAt: string;
            firstDay: string;
            lastDay: string;
            isFinished: boolean;
            days: components["schemas"]["StudiedDayResponse"][];
            settings: components["schemas"]["StudiedQuotingRulesResponse"][];
        };
        RemainingHedgeResponse: {
            at: string;
            units: number;
        };
        StudiedDayResponse: {
            day: string;
            recordedRequests: number;
            withoutATrade: number;
            withoutAMarket: number;
            partsTooBusyToReplay: number;
            isUnanswered: boolean;
            settings: components["schemas"]["ComparedQuotingRulesResponse"][];
        };
        StudiedQuotingRulesResponse: {
            rules: components["schemas"]["QuotingRuleRequest"][];
            total: components["schemas"]["ComparedQuotingRulesResponse"];
        };
    };
    responses: never;
    parameters: never;
    requestBodies: never;
    headers: never;
    pathItems: never;
};
export type ComparedHedgeResponse = components['schemas']['ComparedHedgeResponse'];
export type ComparedQuotingRulesResponse = components['schemas']['ComparedQuotingRulesResponse'];
export type HedgeComparisonRequest = components['schemas']['HedgeComparisonRequest'];
export type HedgeComparisonResponse = components['schemas']['HedgeComparisonResponse'];
export type HedgeSettingRequest = components['schemas']['HedgeSettingRequest'];
export type HorizonMarkOutResponse = components['schemas']['HorizonMarkOutResponse'];
export type HttpValidationProblemDetails = components['schemas']['HttpValidationProblemDetails'];
export type ProblemDetails = components['schemas']['ProblemDetails'];
export type QuotingRuleRequest = components['schemas']['QuotingRuleRequest'];
export type QuotingRulesComparisonRequest = components['schemas']['QuotingRulesComparisonRequest'];
export type QuotingRulesComparisonResponse = components['schemas']['QuotingRulesComparisonResponse'];
export type QuotingRulesSettingRequest = components['schemas']['QuotingRulesSettingRequest'];
export type QuotingRulesStudyRequest = components['schemas']['QuotingRulesStudyRequest'];
export type QuotingRulesStudyResponse = components['schemas']['QuotingRulesStudyResponse'];
export type RemainingHedgeResponse = components['schemas']['RemainingHedgeResponse'];
export type StudiedDayResponse = components['schemas']['StudiedDayResponse'];
export type StudiedQuotingRulesResponse = components['schemas']['StudiedQuotingRulesResponse'];
