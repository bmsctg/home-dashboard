using System.Net;
using System.Text;

namespace HomeDashboard.Tests.Fakes;

/// <summary>Answers requests from a route table (path-and-query prefix -> response). Unknown paths get 404.</summary>
internal sealed class StubHttpHandler : HttpMessageHandler
{
    private readonly List<(string Prefix, Func<HttpResponseMessage> Respond)> _routes = [];
    private readonly List<Uri> _requests = [];

    public IReadOnlyList<Uri> Requests => _requests;

    public StubHttpHandler OnFile(string pathPrefix, string fixture, string mediaType = "application/json") =>
        On(pathPrefix, () => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(TestData.Text(fixture), Encoding.UTF8, mediaType),
        });

    public StubHttpHandler OnStatus(string pathPrefix, HttpStatusCode status) =>
        On(pathPrefix, () => new HttpResponseMessage(status));

    public StubHttpHandler On(string pathPrefix, Func<HttpResponseMessage> respond)
    {
        _routes.Add((pathPrefix, respond));
        return this;
    }

    public HttpClient CreateClient(string baseAddress) => new(this) { BaseAddress = new Uri(baseAddress) };

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri!;
        lock (_requests)
        {
            _requests.Add(uri);
        }

        var match = _routes.FirstOrDefault(r => uri.PathAndQuery.StartsWith(r.Prefix, StringComparison.Ordinal));
        return Task.FromResult(match.Respond is null ? new HttpResponseMessage(HttpStatusCode.NotFound) : match.Respond());
    }
}
