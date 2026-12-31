export type components = {
    schemas: {
        CalibrateUnderlyingPricingParametersRequest: {
            underlyingSymbols: null | string[];
        };
        CalibrationOutcomeResponse: {
            underlyingSymbol: string;
            isCalibrated: boolean;
            rejection: null | string;
            missingMarketData: null | string;
        };
        ExpiryPricingHoldDescription: {
            expiryDate: string;
            volatility: number | null;
            riskFreeRate: number | null;
            dividendYield: number | null;
        };
        HoldExpiryPricingParametersRequest: {
            volatility: number | null;
            riskFreeRate: number | null;
            dividendYield: number | null;
            expectedVersion: number;
            reason?: null | string;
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
        PricingParametersRevisionDescription: {
            version: number;
            volatility: number;
            riskFreeRate: number;
            dividendYield: number;
            forcesVolatility: boolean;
            forcesCarry: boolean;
            origin: string;
            changedBy: string;
            changedAt: string;
            reason?: null | string;
        };
        SetUnderlyingPricingParametersRequest: {
            volatility: number;
            riskFreeRate: number;
            dividendYield: number;
            expectedVersion: number | null;
            forcesVolatility: boolean;
            forcesCarry: boolean;
            reason?: null | string;
        };
        UnderlyingPricingParametersDescription: {
            underlyingSymbol: string;
            volatility: number;
            riskFreeRate: number;
            dividendYield: number;
            version: number;
            updatedAt: string;
            forcesVolatility: boolean;
            forcesCarry: boolean;
            origin: string;
            changedBy: string;
            expiryHolds?: null | components["schemas"]["ExpiryPricingHoldDescription"][];
        };
    };
    responses: never;
    parameters: never;
    requestBodies: never;
    headers: never;
    pathItems: never;
};
export type CalibrateUnderlyingPricingParametersRequest = components['schemas']['CalibrateUnderlyingPricingParametersRequest'];
export type CalibrationOutcomeResponse = components['schemas']['CalibrationOutcomeResponse'];
export type ExpiryPricingHoldDescription = components['schemas']['ExpiryPricingHoldDescription'];
export type HoldExpiryPricingParametersRequest = components['schemas']['HoldExpiryPricingParametersRequest'];
export type HttpValidationProblemDetails = components['schemas']['HttpValidationProblemDetails'];
export type PricingParametersRevisionDescription = components['schemas']['PricingParametersRevisionDescription'];
export type SetUnderlyingPricingParametersRequest = components['schemas']['SetUnderlyingPricingParametersRequest'];
export type UnderlyingPricingParametersDescription = components['schemas']['UnderlyingPricingParametersDescription'];
