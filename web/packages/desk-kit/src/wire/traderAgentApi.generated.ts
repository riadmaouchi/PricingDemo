export type components = {
    schemas: {
        ActionReviewResponse: {
            action: "PullPrice" | "HaltDesk" | "WidenSpread" | "NarrowSpread" | "ResumePrice" | "ShiftVolatility" | "ChangeDeskMarks";
            proposed: number;
            accepted: number;
            rejected: number;
            unanswered: number;
            outOfDate: number;
            ranAlone: number;
        };
        ActionSettingRequest: {
            action: null | string;
            autonomy: null | string;
            bound: number;
        };
        ActionSettingResponse: {
            action: "PullPrice" | "HaltDesk" | "WidenSpread" | "NarrowSpread" | "ResumePrice" | "ShiftVolatility" | "ChangeDeskMarks";
            autonomy: "Off" | "Propose" | "Bounded" | "Auto";
            bound: number;
            mostAutonomy: "Off" | "Propose" | "Bounded" | "Auto";
            mostBound: number;
        };
        AnswerEventResponse: {
            text?: null | string;
            reading?: null | string;
            ending?: null | string;
            tokensSpentToday?: number | null;
            events?: null | components["schemas"]["DeskEventResponse"][];
        };
        AssistantActionsResponse: {
            isSwitchedOff: boolean;
            offeredActions: ("PullPrice" | "HaltDesk" | "WidenSpread" | "NarrowSpread" | "ResumePrice" | "ShiftVolatility" | "ChangeDeskMarks")[];
            settings: components["schemas"]["ActionSettingResponse"][];
            proposals: components["schemas"]["ProposalResponse"][];
        };
        AssistantReviewResponse: {
            tokens: components["schemas"]["DayOfTokensResponse"][];
            actions: components["schemas"]["ActionReviewResponse"][];
        };
        AssistantSettingsRequest: {
            settings: null | components["schemas"]["ActionSettingRequest"][];
        };
        AssistantStatusResponse: {
            isOn: boolean;
            tokensSpentToday: number;
            dailyTokens: number;
            secondsBetweenLooks: number;
        };
        AssistantSwitchRequest: {
            isSwitchedOff: boolean;
        };
        DayOfTokensResponse: {
            day: string;
            tokens: number;
        };
        DecisionResponse: {
            outcome: string;
            proposal: null | components["schemas"]["ProposalResponse"];
        };
        DeskEventResponse: {
            kind: string;
            told: string;
        };
        FollowedChainRequest: {
            underlyingSymbol: null | string;
            expiryDate: string;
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
        LookRequest: {
            language: null | string;
            chains?: null | components["schemas"]["FollowedChainRequest"][];
            signalThresholdInTicks: number;
        };
        ProblemDetails: {
            type?: null | string;
            title?: null | string;
            status?: number | null;
            detail?: null | string;
            instance?: null | string;
        };
        ProposalResponse: {
            id: string;
            action: "PullPrice" | "HaltDesk" | "WidenSpread" | "NarrowSpread" | "ResumePrice" | "ShiftVolatility" | "ChangeDeskMarks";
            requestId: null | string;
            value: number | null;
            why: string;
            status: "Waiting" | "Approved" | "Rejected" | "Expired" | "OutOfDate" | "Done" | "RefusedByTheDesk";
            ranAlone: boolean;
            proposedAt: string;
            expiresAt: string;
            marks?: null | components["schemas"]["ProposedMarksResponse"];
        };
        ProposedMarksResponse: {
            underlyingSymbol: string;
            expiryDate: string;
            atTheMoneyShift: number;
            skewShift: number;
        };
        QuestionRequest: {
            text: null | string;
        };
    };
    responses: never;
    parameters: never;
    requestBodies: never;
    headers: never;
    pathItems: never;
};
export type ActionReviewResponse = components['schemas']['ActionReviewResponse'];
export type ActionSettingRequest = components['schemas']['ActionSettingRequest'];
export type ActionSettingResponse = components['schemas']['ActionSettingResponse'];
export type AnswerEventResponse = components['schemas']['AnswerEventResponse'];
export type AssistantActionsResponse = components['schemas']['AssistantActionsResponse'];
export type AssistantReviewResponse = components['schemas']['AssistantReviewResponse'];
export type AssistantSettingsRequest = components['schemas']['AssistantSettingsRequest'];
export type AssistantStatusResponse = components['schemas']['AssistantStatusResponse'];
export type AssistantSwitchRequest = components['schemas']['AssistantSwitchRequest'];
export type DayOfTokensResponse = components['schemas']['DayOfTokensResponse'];
export type DecisionResponse = components['schemas']['DecisionResponse'];
export type DeskEventResponse = components['schemas']['DeskEventResponse'];
export type FollowedChainRequest = components['schemas']['FollowedChainRequest'];
export type HttpValidationProblemDetails = components['schemas']['HttpValidationProblemDetails'];
export type LookRequest = components['schemas']['LookRequest'];
export type ProblemDetails = components['schemas']['ProblemDetails'];
export type ProposalResponse = components['schemas']['ProposalResponse'];
export type ProposedMarksResponse = components['schemas']['ProposedMarksResponse'];
export type QuestionRequest = components['schemas']['QuestionRequest'];
