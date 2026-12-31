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
        ListOptionChainRequest: {
            underlyingSymbol: string;
            expiryDate: string;
            strikes: number[];
        };
        OptionChainPage: {
            contracts: components["schemas"]["OptionContractDescription"][];
            nextPageAfterSymbol: null | string;
        };
        OptionChainReconciliationSummary: {
            listedChains: number;
            revisedChains: number;
            addedContracts: number;
            listedOnVenues: number;
            revisedListings: number;
            delistedListings: number;
            unavailableVenues: string[];
        };
        OptionContractDescription: {
            optionId: string;
            symbol: string;
            underlyingSymbol: string;
            right: components["schemas"]["OptionRightDescription"];
            strike: number;
            expiryDate: string;
            venueListings: components["schemas"]["VenueListingDescription"][];
        };
        OptionRightDescription: number;
        ProblemDetailsResponse: {
            title: string;
            detail: string;
        };
        TickSizeStepDescription: {
            fromPrice: number;
            tickSize: number;
        };
        VenueListingDescription: {
            venue: string;
            venueSymbol: string;
            premiumCurrency: string;
            contractMultiplier: number;
            minimumQuantity: number;
            baseTickSize: number;
            tickSizeSteps: components["schemas"]["TickSizeStepDescription"][];
            delistedAt: null | string;
        };
    };
    responses: never;
    parameters: never;
    requestBodies: never;
    headers: never;
    pathItems: never;
};
export type HttpValidationProblemDetails = components['schemas']['HttpValidationProblemDetails'];
export type ListOptionChainRequest = components['schemas']['ListOptionChainRequest'];
export type OptionChainPage = components['schemas']['OptionChainPage'];
export type OptionChainReconciliationSummary = components['schemas']['OptionChainReconciliationSummary'];
export type OptionContractDescription = components['schemas']['OptionContractDescription'];
export type OptionRightDescription = components['schemas']['OptionRightDescription'];
export type ProblemDetailsResponse = components['schemas']['ProblemDetailsResponse'];
export type TickSizeStepDescription = components['schemas']['TickSizeStepDescription'];
export type VenueListingDescription = components['schemas']['VenueListingDescription'];
