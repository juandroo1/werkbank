using System.Text.Json;

using global::Anthropic;
using global::Anthropic.Exceptions;
using global::Anthropic.Models.Beta.Messages;

namespace Werkbank.Core.Llm.Anthropic;

/// <summary>
/// Backend <c>api</c>: the Anthropic Messages API through the official SDK (plan.md, sections 2 and 3). Always streams,
/// always on the beta endpoint (refusal fallback now, server-side compaction later). The SDK retries 408, 409, 429 and
/// 5xx itself; if a stream breaks off after it started, the partial answer is discarded and the request is sent again
/// at most <see cref="MaxStreamRetries"/> times.
/// </summary>
public sealed class AnthropicModelClient : IModelClient, IDisposable
{
    /// <summary>Fixed, so an environment variable like ANTHROPIC_BASE_URL cannot send the key elsewhere.</summary>
    public const string ApiBaseUrl = "https://api.anthropic.com";

    public const int MaxStreamRetries = 2;

    private readonly AnthropicClient client;

    /// <summary>Version of the Anthropic SDK, for the bench results (spec AK-9.4).</summary>
    public static string SdkVersion { get; } =
        typeof(AnthropicClient).Assembly.GetName().Version is { } version ? $"{version.Major}.{version.Minor}.{version.Build}" : "unbekannt";

    public AnthropicModelClient(string apiKey)
        : this(apiKey, httpClient: null, sdkMaxRetries: 2)
    {
    }

    /// <summary>Tests pass an <see cref="HttpClient"/> with a fake handler; tests never call the real API.</summary>
    internal AnthropicModelClient(string apiKey, HttpClient? httpClient, int sdkMaxRetries)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);

        client = httpClient is null
            ? new AnthropicClient { ApiKey = apiKey, BaseUrl = ApiBaseUrl, MaxRetries = sdkMaxRetries }
            : new AnthropicClient { ApiKey = apiKey, BaseUrl = ApiBaseUrl, MaxRetries = sdkMaxRetries, HttpClient = httpClient };
    }

    public async Task<ModelResponse> SendAsync(ModelRequest request, IModelStreamObserver? observer = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var body = RequestBuilder.ToElements(RequestBuilder.Body(request));
        var headers = new Dictionary<string, JsonElement>();
        var betas = RequestBuilder.Betas(request);
        var parameters = MessageCreateParams.FromRawUnchecked(headers, new Dictionary<string, JsonElement>(), body);
        if (betas.Count > 0)
        {
            parameters = parameters with { Betas = [.. betas] };
        }

        for (var attempt = 0; ; attempt++)
        {
            var accumulator = new StreamAccumulator(observer);
            try
            {
                await foreach (var streamEvent in client.Beta.Messages.CreateStreaming(parameters, cancellationToken))
                {
                    accumulator.Add(streamEvent.Json);
                }

                return accumulator.Build();
            }
            catch (Exception exception) when (accumulator.Started
                && IsStreamFailure(exception)
                && attempt < MaxStreamRetries
                && !cancellationToken.IsCancellationRequested)
            {
                observer?.OnRetry(attempt + 1, exception);
            }
        }
    }

    public void Dispose() => client.Dispose();

    private static bool IsStreamFailure(Exception exception) => exception
        is StreamInterruptedException
        or AnthropicSseException
        or AnthropicIOException
        or IOException
        or HttpRequestException;
}
