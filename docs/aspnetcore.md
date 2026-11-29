# ASP.NET Core and Microsoft.Extensions.Logging

Install `Sunmeat.Pulse.Extensions.Logging` for a standard provider. Install `Sunmeat.Pulse.AspNetCore` for request completion logging. `AddPulse` registers the provider for `ILogger`, `ILogger<T>`, Generic Host, and the logging source generator. Standard Information maps to Info. Scopes and event IDs are captured.

```csharp
using Sunmeat.Pulse;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
builder.Logging.AddPulse(options => options.WriteTo.File("logs/web.jsonl"));
var app = builder.Build();
app.UseRouting();
app.UsePulseRequestLogging();
app.MapGet("/orders/{id:int}", (int id) => id);
await app.RunAsync();
```

The request middleware emits method, route pattern, status, duration, request ID, and trace ID. It excludes the raw URL, query, body, cookies, and authorization headers. Other providers and application code follow their own rules, which is why the example filters routine ASP.NET Core diagnostic events. Use `Services.FlushPulseAsync()` when a non-hosted consumer needs an explicit flush.
