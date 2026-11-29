# HTTP destination

Install `Sunmeat.Pulse.Http` and register an explicit endpoint. The sink POSTs arrays of redacted events using a reused client. It supports per-attempt timeouts, request headers, GZip, bounded retries, and Retry-After for throttling. Other 4xx errors fail the batch. The default client uses normal TLS validation and disables automatic redirects. A caller-supplied client follows its own settings.

```csharp
options.WriteTo.Http("https://logs.example.com/events", http =>
{
    http.Compress = true;
    http.RetryCount = 2;
}, delivery => delivery.MinimumLevel = PulseLevel.Warning);
```

A server can accept a request before the client loses its response. Use the event ID to recognize duplicates if your server supports it. OpenTelemetry, Syslog, and vendor-specific destinations are outside the prepared release.
