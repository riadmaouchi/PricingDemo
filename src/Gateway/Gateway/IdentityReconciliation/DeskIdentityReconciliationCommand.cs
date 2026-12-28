namespace Gateway.IdentityReconciliation;

public static class DeskIdentityReconciliationCommand
{
    public const string CommandLineSwitch = "--reconcile-desk-identity";

    public static bool IsRequested(IReadOnlyCollection<string> commandLineArguments) => commandLineArguments.Contains(CommandLineSwitch);

    public static async Task RunAsync()
    {
        var settings = DeskIdentitySettings.Of(new ConfigurationBuilder().AddEnvironmentVariables().Build());
        using var keycloak = new SocketsHttpHandler();
        await RunAsync(settings, keycloak, TimeProvider.System, Console.Out, CancellationToken.None);
    }

    public static async Task RunAsync(DeskIdentitySettings settings, HttpMessageHandler keycloak, TimeProvider clock, TextWriter log, CancellationToken cancellationToken)
    {
        using var session = new KeycloakAdministratorSession(settings, clock, keycloak);
        using var administration = new HttpClient(session);
        administration.BaseAddress = settings.KeycloakUrl;
        administration.DefaultRequestHeaders.UserAgent.ParseAdd("pricing-platform");
        await new DeskIdentityReconciliation(settings, new KeycloakRealm(administration, settings.Realm), clock, log).RunAsync(cancellationToken);
    }
}
