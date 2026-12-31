export type components = {
    schemas: {
        EconomicCalendarResponse: {
            events: components["schemas"]["EconomicEventResponse"][];
            unavailableKinds: ("CentralBankDecision" | "CentralBankPressConference" | "Inflation" | "Employment" | "GrossDomesticProduct" | "ConsumerSpending")[];
        };
        EconomicEventResponse: {
            kind: "CentralBankDecision" | "CentralBankPressConference" | "Inflation" | "Employment" | "GrossDomesticProduct" | "ConsumerSpending";
            scheduledAt: string;
            source: string;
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
        VenueAnnouncementResponse: {
            venue: string;
            kind: "Maintenance" | "Incident" | "Delisting" | "ContractChange";
            title: string;
            link: null | string;
            publishedAt: string;
        };
        VenueNewsResponse: {
            announcements: components["schemas"]["VenueAnnouncementResponse"][];
            unavailableVenues: string[];
        };
    };
    responses: never;
    parameters: never;
    requestBodies: never;
    headers: never;
    pathItems: never;
};
export type EconomicCalendarResponse = components['schemas']['EconomicCalendarResponse'];
export type EconomicEventResponse = components['schemas']['EconomicEventResponse'];
export type HttpValidationProblemDetails = components['schemas']['HttpValidationProblemDetails'];
export type VenueAnnouncementResponse = components['schemas']['VenueAnnouncementResponse'];
export type VenueNewsResponse = components['schemas']['VenueNewsResponse'];
