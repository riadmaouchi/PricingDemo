using System.Net;
using System.Text;

namespace Instruments.Adapters.Tests;

public sealed class RecordedVenueResponses(Func<Uri, string> responseFor) : HttpMessageHandler
{
    public List<Uri> RequestedUris { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        RequestedUris.Add(request.RequestUri!);
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(responseFor(request.RequestUri!), Encoding.UTF8, "application/json"),
        });
    }
}
