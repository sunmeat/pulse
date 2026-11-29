using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Sunmeat.Pulse.IntegrationTests;

public sealed class ProviderTests
{
    [Fact]
    public async Task SqliteBatchesPreserveStructuredRedactedEventsAndQuotes()
    {
        var directory = Directory.CreateTempSubdirectory("pulse-db-").FullName;
        var path = Path.Combine(directory, "events.sqlite");
        try
        {
            await using (var log = Pulse.Create("Database", options =>
            {
                options.StrictDelivery = true;
                options.WriteTo.SQLite(path, sqlite => { sqlite.CreateTable = true; sqlite.Table = "event_log"; });
            }))
            {
                log.Info("User {Name} password {Password}", "O'Brien; DROP TABLE event_log", "private");
                log.Error(new InvalidOperationException("failed"), "Failure");
                await log.FlushAsync();
            }

            await using var database = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
            await database.OpenAsync();
            using var select = database.CreateCommand();
            select.CommandText = "SELECT message, category, event_json FROM event_log ORDER BY timestamp";
            await using var reader = await select.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Contains("O'Brien; DROP TABLE event_log", reader.GetString(0));
            Assert.DoesNotContain("private", reader.GetString(0));
            Assert.Equal("Database", reader.GetString(1));
            Assert.Equal("[REDACTED]", PulseEventJson.Deserialize(reader.GetString(2)).Properties["Password"].GetString());
            Assert.True(await reader.ReadAsync());
            Assert.Equal("InvalidOperationException", PulseEventJson.Deserialize(reader.GetString(2)).Exception?.Type);
            Assert.False(await reader.ReadAsync());
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task SqliteFailureUsesFallbackWithoutCreatingAnUnapprovedDatabase()
    {
        var directory = Directory.CreateTempSubdirectory("pulse-db-").FullName;
        var path = Path.Combine(directory, "missing.sqlite");
        var memory = Pulse.CreateMemorySink();
        try
        {
            await using var log = Pulse.Create(configure: options =>
            {
                var target = options.WriteTo.SQLite(path);
                target.FallbackTo.Sink(() => memory);
            });
            log.Error("Fallback");
            await log.FlushAsync();
            Assert.False(File.Exists(path));
            Assert.Equal(1, log.DeliveryStats.Recovered);
            Assert.Equal("Fallback", Assert.Single(memory.Events).Message);
            Assert.Throws<ArgumentException>(() => Pulse.Create(configure: options =>
                options.WriteTo.SQLite(path, sql => sql.Table = "x;drop")));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task HttpRetriesThrottleAndSendsCompressedRedactedBatch()
    {
        using var handler = new RetryHandler();
        using var http = new HttpClient(handler);
        await using var log = Pulse.Create(configure: options =>
        {
            options.StrictDelivery = true;
            options.WriteTo.Http("https://logs.example.test/events", sink =>
            {
                sink.Client = http;
                sink.Headers["Authorization"] = "Bearer sample-only";
                sink.Compress = true;
                sink.RetryDelay = TimeSpan.Zero;
                sink.RetryCount = 1;
            });
        });
        log.Info("User {User} token {AccessToken}", 5, "private");
        await log.FlushAsync();
        Assert.Equal(2, handler.Calls);
        Assert.Equal("sample-only", handler.Auth);
        Assert.Equal("gzip", handler.Encoding);
        Assert.DoesNotContain("private", handler.Body);
        using var json = JsonDocument.Parse(handler.Body);
        Assert.Equal("[REDACTED]", json.RootElement[0].GetProperty("properties").GetProperty("AccessToken").GetString());
    }

    [Fact]
    public async Task AspNetCorePreservesPipelineAndKeepsRequestSecretsOutOfCompletionEvent()
    {
        var memory = Pulse.CreateMemorySink();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseKestrel().UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
        builder.Logging.AddPulse(options => options.WriteTo.Memory(memory));
        builder.Logging.AddPulse(options => options.Application = "TestApp");

        await using var app = builder.Build();
        app.UseRouting();
        app.UsePulseRequestLogging();
        app.MapGet("/orders/{id:int}", (int id, ILogger<ProviderTests> logger) =>
        {
            using var scope = logger.BeginScope(new Dictionary<string, object?> { ["ScopeId"] = id });
            logger.LogInformation(new EventId(17, "Read"), "Read order {OrderId} with {ApiKey}", id, "template-secret");
            return id;
        });
        await app.StartAsync();
        var addresses = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!;
        using var client = new HttpClient { BaseAddress = new Uri(Assert.Single(addresses.Addresses)) };
        using var request = new HttpRequestMessage(HttpMethod.Get, "/orders/51?access_token=query-secret");
        request.Headers.Add("Authorization", "Bearer header-secret");
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("51", await response.Content.ReadAsStringAsync());
        await app.Services.FlushPulseAsync();

        var requestEvent = Assert.Single(memory.Events.Where(item => item.Properties.ContainsKey("Route")));
        Assert.Equal("/orders/{id:int}", requestEvent.Properties["Route"].GetString());
        Assert.Equal(200, requestEvent.Properties["StatusCode"].GetInt32());
        Assert.NotNull(requestEvent.TraceId);
        var structured = Assert.Single(memory.Events.Where(item => item.Properties.ContainsKey("OrderId")));
        Assert.Equal(51, structured.Properties["ScopeId"].GetInt32());
        Assert.Equal(17, structured.Properties["EventId"].GetInt32());
        Assert.Equal("Read order 51 with [REDACTED]", structured.Message);
        Assert.Equal("TestApp", structured.Application);
        var serialized = PulseEventJson.Serialize(requestEvent) + PulseEventJson.Serialize(structured);
        Assert.DoesNotContain("header-secret", serialized);
        Assert.DoesNotContain("query-secret", serialized);
        Assert.DoesNotContain("template-secret", serialized);
        await app.StopAsync();
    }

    private sealed class RetryHandler : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public string? Auth { get; private set; }
        public string? Encoding { get; private set; }
        public string Body { get; private set; } = "";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            Auth = request.Headers.Authorization?.Parameter;
            Encoding = request.Content!.Headers.ContentEncoding.SingleOrDefault();
            using var encoded = await request.Content.ReadAsStreamAsync(cancellationToken);
            using var gzip = new GZipStream(encoded, CompressionMode.Decompress);
            using var reader = new StreamReader(gzip);
            Body = await reader.ReadToEndAsync(cancellationToken);

            if (Calls == 1)
                return new HttpResponseMessage(HttpStatusCode.TooManyRequests)
                {
                    Headers = { RetryAfter = new RetryConditionHeaderValue(TimeSpan.Zero) }
                };
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }
    }
}
