using System.Security.Cryptography;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace TokenLedger.Api.IntegrationTests;

public static class TestAccessTokens
{
    public const string Issuer = "https://identity.integration-tests.local/realms/pricing";
    public const string Audience = "token-ledger-api";

    public static readonly SymmetricSecurityKey SigningKey = new(RandomNumberGenerator.GetBytes(32));

    public const string Subject = "integration-trader";

    public static string IssueFor(params string[] scopes) =>
        new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = Audience,
            Expires = TestClock.Current.GetUtcNow().UtcDateTime.AddMinutes(5),
            Claims = new Dictionary<string, object> { ["sub"] = Subject, ["scope"] = string.Join(' ', scopes) },
            SigningCredentials = new SigningCredentials(SigningKey, SecurityAlgorithms.HmacSha256),
        });
}
