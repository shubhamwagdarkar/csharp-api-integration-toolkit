using Polly;
using Polly.Retry;

namespace ApiToolkit.Resilience;

/// <summary>
/// Creates Polly v8 resilience pipelines for HTTP calls.
/// Retry with exponential back-off on 5xx errors and transient network failures.
/// </summary>
public static class ResiliencePipelineFactory
{
    /// <summary>
    /// Creates a resilience pipeline with exponential-backoff retry.
    /// Returns <see cref="ResiliencePipeline{T}.Empty"/> when <paramref name="maxRetries"/> is 0 or less.
    /// </summary>
    /// <param name="maxRetries">Number of retry attempts. Pass 0 to disable retries.</param>
    /// <param name="retryDelay">Base delay between retries. Defaults to 200 ms. Pass <see cref="TimeSpan.Zero"/> in tests.</param>
    public static ResiliencePipeline<HttpResponseMessage> Create(
        int maxRetries = 3,
        TimeSpan? retryDelay = null)
    {
        if (maxRetries <= 0)
            return ResiliencePipeline<HttpResponseMessage>.Empty;

        var delay = retryDelay ?? TimeSpan.FromMilliseconds(200);

        return new ResiliencePipelineBuilder<HttpResponseMessage>()
            .AddRetry(new RetryStrategyOptions<HttpResponseMessage>
            {
                MaxRetryAttempts = maxRetries,
                Delay = delay,
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true,
                ShouldHandle = new PredicateBuilder<HttpResponseMessage>()
                    .HandleResult(r => (int)r.StatusCode >= 500)
                    .Handle<HttpRequestException>(),
            })
            .Build();
    }
}
