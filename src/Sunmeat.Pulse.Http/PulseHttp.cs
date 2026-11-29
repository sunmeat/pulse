using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;

namespace Sunmeat.Pulse;

/// <summary>Options for a batched HTTP or HTTPS log destination.</summary>
public sealed class PulseHttpOptions
{
    /// <summary>Maximum duration of one request attempt.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(10);
    /// <summary>Maximum retry attempts after the initial request.</summary>
    public int RetryCount { get; set; } = 2;
    /// <summary>Initial delay for network errors and retryable status codes.</summary>
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromMilliseconds(200);
    /// <summary>Maximum delay when handling exponential backoff or Retry-After.</summary>
    public TimeSpan MaxRetryDelay { get; set; } = TimeSpan.FromSeconds(30);
    /// <summary>Maximum UTF-8 bytes in one uncompressed request.</summary>
    public int MaxBatchBytes { get; set; } = 4 * 1024 * 1024;
    /// <summary>Enables GZip request compression.</summary>
    public bool Compress { get; set; }
    /// <summary>Optional caller-owned client for the destination.</summary>
    public HttpClient? Client { get; set; }
    /// <summary>Request headers, including optional authorization.</summary>
    public IDictionary<string, string> Headers { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}

/// <summary>Registers a bounded HTTP logging destination.</summary>
public static class PulseHttpExtensions
{
    /// <summary>Sends redacted events to an explicitly configured HTTP or HTTPS endpoint.</summary>
    public static PulseSinkOptions Http(this PulseDestinations destinations, string endpoint,
        Action<PulseHttpOptions>? configure = null, Action<PulseSinkOptions>? delivery = null)
    {
        ArgumentNullException.ThrowIfNull(destinations);
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") ||
            !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Fragment))
            throw new ArgumentException("A valid HTTP or HTTPS endpoint is required.", nameof(endpoint));

        var options = new PulseHttpOptions();
        configure?.Invoke(options);
        var snapshot = new HttpSettings(options.Timeout, options.RetryCount, options.RetryDelay, options.MaxRetryDelay,
            options.MaxBatchBytes, options.Compress, options.Client, options.Headers.ToArray());
        if (snapshot.Timeout <= TimeSpan.Zero || snapshot.Timeout > TimeSpan.FromMinutes(10) ||
            snapshot.RetryCount is < 0 or > 8 || snapshot.RetryDelay < TimeSpan.Zero ||
            snapshot.MaxRetryDelay < snapshot.RetryDelay || snapshot.MaxRetryDelay > TimeSpan.FromMinutes(5) ||
            snapshot.MaxBatchBytes is < 1024 or > 64 * 1024 * 1024)
            throw new ArgumentException("Invalid HTTP destination options.");

        using var validation = new HttpRequestMessage(HttpMethod.Post, uri);
        try
        {
            foreach (var (key, value) in snapshot.Headers)
                validation.Headers.Add(key, value);
        }
        catch (Exception error) when (error is FormatException or ArgumentException or InvalidOperationException)
        {
            throw new ArgumentException("An HTTP destination header is invalid.");
        }

        return destinations.Sink("HTTP", () => new HttpSink(uri, snapshot), delivery);
    }
}

internal sealed record HttpSettings(TimeSpan Timeout, int RetryCount, TimeSpan RetryDelay,
    TimeSpan MaxRetryDelay, int MaxBatchBytes, bool Compress, HttpClient? Client, KeyValuePair<string, string>[] Headers);

internal sealed class HttpSink(Uri endpoint, HttpSettings settings) : IPulseSink
{
    private readonly HttpClient client = settings.Client ?? new HttpClient(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        PooledConnectionLifetime = TimeSpan.FromMinutes(10)
    });

    public ValueTask WriteAsync(PulseEvent logEvent, CancellationToken cancellationToken) => WriteBatchAsync([logEvent], cancellationToken);

    public async ValueTask WriteBatchAsync(IReadOnlyList<PulseEvent> events, CancellationToken cancellationToken)
    {
        var bytes = PulseEventJson.SerializeBatch(events);
        if (bytes.Length > settings.MaxBatchBytes)
        {
            if (events.Count == 1)
                throw new InvalidOperationException("The HTTP event exceeds the configured batch limit.");
            var pivot = events.Count / 2;
            await WriteBatchAsync(events.Take(pivot).ToArray(), cancellationToken).ConfigureAwait(false);
            await WriteBatchAsync(events.Skip(pivot).ToArray(), cancellationToken).ConfigureAwait(false);
            return;
        }

        if (settings.Compress)
        {
            using var compressed = new MemoryStream();
            await using (var gzip = new GZipStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
                await gzip.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
            bytes = compressed.ToArray();
        }

        for (var attempt = 0; ; attempt++)
        {
            var delay = settings.RetryDelay.TotalMilliseconds * (1 << attempt);
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(settings.Timeout);
                using var request = new HttpRequestMessage(HttpMethod.Post, endpoint) { Content = new ByteArrayContent(bytes) };
                request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                if (settings.Compress)
                    request.Content.Headers.ContentEncoding.Add("gzip");
                foreach (var (name, value) in settings.Headers)
                    request.Headers.Add(name, value);

                using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
                if (response.IsSuccessStatusCode)
                    return;
                if (attempt >= settings.RetryCount ||
                    (int)response.StatusCode < 500 && response.StatusCode is not (HttpStatusCode.TooManyRequests or HttpStatusCode.RequestTimeout))
                    throw new HttpRequestException("The HTTP log destination rejected the batch.", null, response.StatusCode);
                var retryAfter = response.Headers.RetryAfter;
                var requested = retryAfter?.Delta ?? retryAfter?.Date - DateTimeOffset.UtcNow;
                if (requested is { } wait)
                    delay = Math.Max(delay, wait.TotalMilliseconds);
            }
            catch (HttpRequestException ex) when (ex.StatusCode is null && attempt < settings.RetryCount) { }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && attempt < settings.RetryCount) { }

            await Task.Delay(TimeSpan.FromMilliseconds(Math.Min(delay, settings.MaxRetryDelay.TotalMilliseconds)), cancellationToken)
                .ConfigureAwait(false);
        }
    }

    public ValueTask DisposeAsync()
    {
        if (settings.Client is null)
            client.Dispose();
        return ValueTask.CompletedTask;
    }
}
