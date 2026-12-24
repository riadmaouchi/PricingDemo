using System.Net.Http.Headers;
using TraderAgent.Adapters.Readings;

namespace TraderAgent.Api;

public sealed class SignedInTrader(IHttpContextAccessor request) : ISignedInTrader
{
    public string? AccessToken =>
        AuthenticationHeaderValue.TryParse(request.HttpContext?.Request.Headers.Authorization, out var authorization) ? authorization.Parameter : null;
}
