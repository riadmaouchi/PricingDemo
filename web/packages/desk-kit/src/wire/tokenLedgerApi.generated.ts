export type components = {
    schemas: {
        AccountFreezeRequest: {
            reason: null | string;
        };
        AccountFreezeResponse: {
            accountId: string;
            reason: string;
            frozenBy: string;
            frozenAt: string;
            youMayLift: boolean;
        };
        AccountMovementRequest: {
            account: null | string;
            amount: number;
        };
        ClientMarginResponse: {
            accountId: string;
            isMeasured: boolean;
            required: number | null;
            pledged: number;
            haircut: number;
            collateralValue: number;
            tokensMissing: number | null;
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
        IssuanceAwaitingApprovalResponse: {
            movementId: string;
            account: string;
            amount: number;
        };
        IssuanceRequestResponse: {
            movementId: string;
            account: string;
            amount: number;
            requestedBy: string;
            requestedAt: string;
            youMayApprove: boolean;
        };
        MarginCallResponse: {
            accountId: string;
            tokensMissing: number;
            calledAt: string;
            dueAt: string;
            metAt: null | string;
            isOverdue: boolean;
        };
        OptionHoldingResponse: {
            optionId: string;
            underlyingSymbol: string;
            expiryDate: string;
            strike: number;
            right: string;
            quantity: number;
        };
        OwnAccountResponse: {
            balance: number;
            dollarsAwaitingIssuance: number;
            pledged: number;
            margin: components["schemas"]["OwnMarginResponse"];
            settlementsAreOpen: boolean;
            isFrozen: boolean;
            movements: components["schemas"]["OwnMovementResponse"][];
            settlements: components["schemas"]["OwnSettlementResponse"][];
        };
        OwnMarginResponse: {
            isMeasured: boolean;
            required: number | null;
            collateralValue: number;
            tokensMissing: number | null;
            callDueAt: null | string;
        };
        OwnMovementResponse: {
            movementId: string;
            kind: "Deposit" | "Issuance" | "Transfer" | "Redemption" | "Pledge" | "PledgeRelease";
            isReceived: boolean;
            amount: number;
            recordedAt: string;
        };
        OwnSettlementResponse: {
            tradeId: string;
            isBought: boolean;
            underlyingSymbol: string;
            expiryDate: string;
            strike: number;
            right: string;
            quantity: number;
            premium: number;
            tradedAt: string;
            settledAt: null | string;
        };
        ProblemDetails: {
            type?: null | string;
            title?: null | string;
            status?: number | null;
            detail?: null | string;
            instance?: null | string;
        };
        ReserveAuditResponse: {
            isBalanced: boolean;
            reserveDollars: number;
            tokensInCirculation: number;
            tokensHeldByAccounts: number;
            dollarsAwaitingIssuance: number;
            tokensGap: number;
            reserveGap: number;
        };
        SettlementOpeningResponse: {
            referenceToken: string;
            peg: "Unknown" | "Held" | "Strained" | "Lost";
            isOpen: boolean;
        };
        TokenAccountResponse: {
            accountId: string;
            balance: number;
            dollarsAwaitingIssuance: number;
            pledged: number;
            freeze?: null | components["schemas"]["AccountFreezeResponse"];
        };
        TokenMovementResponse: {
            movementId: string;
            kind: string;
            fromAccount: null | string;
            toAccount: null | string;
            amount: number;
            requestedBy: string;
            requestedAt: string;
            reference: null | string;
            approvedBy?: null | string;
        };
        TokenNetworkResponse: {
            agreement: string;
            network: null | string;
            contract: null | string;
            tokensOfTheLedger: number | null;
            tokensOnTheNetwork: number | null;
            movementsWaiting: number | null;
            accountsThatDiffer: string[];
        };
        TradeSettlementResponse: {
            tradeId: string;
            buyer: string;
            seller: string;
            optionId: string;
            underlyingSymbol: string;
            expiryDate: string;
            strike: number;
            right: string;
            quantity: number;
            premium: number;
            tradedAt: string;
            settledAt: null | string;
        };
        TransferRequest: {
            fromAccount: null | string;
            toAccount: null | string;
            amount: number;
            reference?: null | string;
        };
    };
    responses: never;
    parameters: never;
    requestBodies: never;
    headers: never;
    pathItems: never;
};
export type AccountFreezeRequest = components['schemas']['AccountFreezeRequest'];
export type AccountFreezeResponse = components['schemas']['AccountFreezeResponse'];
export type AccountMovementRequest = components['schemas']['AccountMovementRequest'];
export type ClientMarginResponse = components['schemas']['ClientMarginResponse'];
export type HttpValidationProblemDetails = components['schemas']['HttpValidationProblemDetails'];
export type IssuanceAwaitingApprovalResponse = components['schemas']['IssuanceAwaitingApprovalResponse'];
export type IssuanceRequestResponse = components['schemas']['IssuanceRequestResponse'];
export type MarginCallResponse = components['schemas']['MarginCallResponse'];
export type OptionHoldingResponse = components['schemas']['OptionHoldingResponse'];
export type OwnAccountResponse = components['schemas']['OwnAccountResponse'];
export type OwnMarginResponse = components['schemas']['OwnMarginResponse'];
export type OwnMovementResponse = components['schemas']['OwnMovementResponse'];
export type OwnSettlementResponse = components['schemas']['OwnSettlementResponse'];
export type ProblemDetails = components['schemas']['ProblemDetails'];
export type ReserveAuditResponse = components['schemas']['ReserveAuditResponse'];
export type SettlementOpeningResponse = components['schemas']['SettlementOpeningResponse'];
export type TokenAccountResponse = components['schemas']['TokenAccountResponse'];
export type TokenMovementResponse = components['schemas']['TokenMovementResponse'];
export type TokenNetworkResponse = components['schemas']['TokenNetworkResponse'];
export type TradeSettlementResponse = components['schemas']['TradeSettlementResponse'];
export type TransferRequest = components['schemas']['TransferRequest'];
