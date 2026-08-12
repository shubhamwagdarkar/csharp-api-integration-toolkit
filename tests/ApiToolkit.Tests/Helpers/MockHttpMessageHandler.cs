using System.Net;

namespace ApiToolkit.Tests.Helpers;

/// <summary>
/// Queues up (statusCode, responseBody) pairs so each HTTP call dequeues the next response.
/// </summary>
public sealed class MockHttpMessageHandler : HttpMessageHandler
{
    private readonly Queue<(HttpStatusCode Status, string Body)> _queue = new();

    public int RequestCount { get; private set; }
    public List<HttpRequestMessage> Requests { get; } = [];

    public void Enqueue(HttpStatusCode status, string body)
        => _queue.Enqueue((status, body));

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        RequestCount++;
        Requests.Add(request);

        if (_queue.Count == 0)
            throw new InvalidOperationException(
                $"MockHttpMessageHandler queue is empty (call #{RequestCount}).");

        var (status, body) = _queue.Dequeue();
        var response = new HttpResponseMessage(status)
        {
            Content = new StringContent(body)
        };
        return Task.FromResult(response);
    }
}
