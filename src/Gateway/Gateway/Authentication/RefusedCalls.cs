using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;

namespace Gateway.Authentication;

public static class RefusedCalls
{
    public const string MediaType = "application/problem+json";

    public static Task AnswerAsync(HttpContext context, int statusCode)
    {
        context.Response.StatusCode = statusCode;
        return context.Response.WriteAsJsonAsync(
            new ProblemDetails { Status = statusCode, Title = ReasonPhrases.GetReasonPhrase(statusCode) },
            options: null,
            contentType: MediaType,
            context.RequestAborted);
    }
}
