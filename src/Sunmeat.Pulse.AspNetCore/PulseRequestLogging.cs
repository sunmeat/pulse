using System.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;

namespace Sunmeat.Pulse;

/// <summary>Settings for privacy-conscious HTTP request completion events.</summary>
public sealed class PulseRequestOptions
{
    /// <summary>Includes HttpContext.TraceIdentifier as a structured property.</summary>
    public bool IncludeRequestId { get; set; } = true;
    /// <summary>Optional application filter evaluated on completed requests.</summary>
    public Func<HttpContext, bool>? Filter { get; set; }
}

/// <summary>Registers request completion logging through Microsoft.Extensions.Logging.</summary>
public static class PulseRequestExtensions
{
    /// <summary>Logs method, route pattern, status, and duration after the downstream pipeline executes.</summary>
    public static IApplicationBuilder UsePulseRequestLogging(this IApplicationBuilder app, Action<PulseRequestOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(app);
        var options = new PulseRequestOptions();
        configure?.Invoke(options);
        var snapshot = new PulseRequestOptions { IncludeRequestId = options.IncludeRequestId, Filter = options.Filter };
        return app.UseMiddleware<RequestMiddleware>(snapshot);
    }
}

internal sealed partial class RequestMiddleware(RequestDelegate next, ILogger<RequestMiddleware> logger, PulseRequestOptions options)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var start = Stopwatch.GetTimestamp();
        var failure = false;
        try
        {
            await next(context).ConfigureAwait(false);
        }
        catch
        {
            failure = true;
            throw;
        }
        finally
        {
            // Observability must not replace an application response or its original exception.
            try
            {
                if (options.Filter?.Invoke(context) != false)
                    Emit();
            }
            catch (Exception error) when (error is not (OutOfMemoryException or StackOverflowException or AccessViolationException)) { }
        }

        void Emit()
        {
            var activity = Activity.Current;
            var status = failure && !context.Response.HasStarted ? 500 : context.Response.StatusCode;
            var level = failure || status >= 500 ? LogLevel.Error : status >= 400 ? LogLevel.Warning : LogLevel.Information;
            var route = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? "(unmatched)";
            var elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            RequestCompleted(logger, level, context.Request.Method, route, status, elapsed, options.IncludeRequestId ? context.TraceIdentifier : null,
                activity?.IdFormat == ActivityIdFormat.W3C ? activity.TraceId.ToHexString() : null);
        }
    }

    [LoggerMessage(EventId = 100, Message = "{Method} {Route} {StatusCode} in {ElapsedMs:F1} ms ({RequestId}, {TraceId})")]
    private static partial void RequestCompleted(ILogger logger, LogLevel level, string method, string route,
        int statusCode, double elapsedMs, string? requestId, string? traceId);
}
