namespace Gateway.Authentication;

public sealed record SignedInUser(string Subject, string DisplayName, string[] DeskRoles, bool OffersAssistant, bool OffersSimpleMode);
