using System.Net;
using Xunit;
using ApiToolkit.Resilience;
using ApiToolkit.Tests.Helpers;
using FluentAssertions;
using Polly;

namespace ApiToolkit.Tests.Resilience;

public sealed class ResiliencePipelineFactoryTests
{
    // ── Factory output ───────────────────────────────────────────────────────

    [Fact]
    public void Create_ReturnsEmpty_WhenMaxRetriesIsZero()
    {
        var pipeline = ResiliencePipelineFactory.Create(0);
        pipeline.Should().BeSameAs(ResiliencePipeline<HttpResponseMessage>.Empty);
    }

    [Fact]
    public void Create_ReturnsEmpty_WhenMaxRetriesIsNegative()
    {
        var pipeline = ResiliencePipelineFactory.Create(-1);
        pipeline.Should().BeSameAs(ResiliencePipeline<HttpResponseMessage>.Empty);
    }

    [Fact]
    public void Create_ReturnsPipeline_WhenMaxRetriesIsPositive()
    {
        var pipeline = ResiliencePipelineFactory.Create(2);
        pipeline.Should().NotBeNull();
        pipeline.Should().NotBeSameAs(ResiliencePipeline<HttpResponseMessage>.Empty);
    }

    [Fact]
    public void Create_DefaultMaxRetries_ReturnsPipeline()
    {
        var pipeline = ResiliencePipelineFactory.Create();
        pipeline.Should().NotBeNull();
        pipeline.Should().NotBeSameAs(ResiliencePipeline<HttpResponseMessage>.Empty);
    }

    // ── Retry behaviour ──────────────────────────────────────────────────────

    [Fact]
    public async Task Pipeline_RetriesOn500_AndSucceedsOnSecondAttempt()
    {
        var handler = new MockHttpMessageHandler();
        handler.Enqueue(HttpStatusCode.InternalServerError, "error");
        handler.Enqueue(HttpStatusCode.OK, "ok");

        var httpClient = new HttpClient(handler);
        var pipeline = ResiliencePipelineFactory.Create(maxRetries: 1, retryDelay: TimeSpan.Zero);

        var response = await pipeline.ExecuteAsync(async ct =>
            await httpClient.GetAsync("https://example.com/api", ct));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        handler.RequestCount.Should().Be(2);
    }

    [Fact]
    public async Task Pipeline_DoesNotRetryOn200()
    {
        var handler = new MockHttpMessageHandler();
        handler.Enqueue(HttpStatusCode.OK, "ok");

        var httpClient = new HttpClient(handler);
        var pipeline = ResiliencePipelineFactory.Create(maxRetries: 3, retryDelay: TimeSpan.Zero);

        var response = await pipeline.ExecuteAsync(async ct =>
            await httpClient.GetAsync("https://example.com/api", ct));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        handler.RequestCount.Should().Be(1);
    }

    [Fact]
    public async Task Pipeline_DoesNotRetryOn400()
    {
        var handler = new MockHttpMessageHandler();
        handler.Enqueue(HttpStatusCode.BadRequest, "bad request");

        var httpClient = new HttpClient(handler);
        var pipeline = ResiliencePipelineFactory.Create(maxRetries: 3, retryDelay: TimeSpan.Zero);

        var response = await pipeline.ExecuteAsync(async ct =>
            await httpClient.GetAsync("https://example.com/api", ct));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        handler.RequestCount.Should().Be(1);  // 4xx is not retried
    }

    [Fact]
    public async Task Pipeline_ExhaustsRetries_WhenAlwaysFailing()
    {
        var handler = new MockHttpMessageHandler();
        // 1 initial + 2 retries = 3 total
        handler.Enqueue(HttpStatusCode.ServiceUnavailable, "err");
        handler.Enqueue(HttpStatusCode.ServiceUnavailable, "err");
        handler.Enqueue(HttpStatusCode.ServiceUnavailable, "err");

        var httpClient = new HttpClient(handler);
        var pipeline = ResiliencePipelineFactory.Create(maxRetries: 2, retryDelay: TimeSpan.Zero);

        var response = await pipeline.ExecuteAsync(async ct =>
            await httpClient.GetAsync("https://example.com/api", ct));

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        handler.RequestCount.Should().Be(3);
    }
}
