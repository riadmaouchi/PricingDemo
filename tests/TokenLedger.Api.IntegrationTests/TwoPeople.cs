using System.Net;
using System.Net.Http.Headers;

namespace TokenLedger.Api.IntegrationTests;

internal static class TwoPeople
{
    public static HttpClient SecondPerson(this TokenLedgerApiFactory factory)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestAccessTokens.IssueTo(TestAccessTokens.SecondPerson, "token-ledger.read", "token-ledger.move"));
        return client;
    }

    public static async Task IssueWithTwoPeopleAsync(this TokenLedgerApiFactory factory, HttpClient first, string account, decimal amount)
    {
        var movementId = Guid.NewGuid();
        (await AskToIssueAsync(first, movementId, account, amount)).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        (await AskToIssueAsync(factory.SecondPerson(), movementId, account, amount)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    public static Task<HttpResponseMessage> AskToIssueAsync(HttpClient person, Guid movementId, string account, decimal amount) =>
        person.PutAsJsonAsync($"/v1/issuances/{movementId}", new { account, amount }, TestContext.Current.CancellationToken);
}
