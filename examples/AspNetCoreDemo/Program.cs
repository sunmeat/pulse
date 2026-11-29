using Sunmeat.Pulse;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
builder.Logging.AddPulse(options =>
{
    options.Console.Theme = PulseTheme.Nord;
    options.WriteTo.Console();
    options.WriteTo.File("logs/web.jsonl");
});
var application = builder.Build();
application.UseRouting();
application.UsePulseRequestLogging();
application.MapGet("/orders/{id:int}", (int id, ILogger<Program> log) =>
{
    log.LogInformation("Read order {OrderId}", id);
    return new { Id = id };
});
await application.RunAsync();
