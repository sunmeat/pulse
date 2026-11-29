using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace Sunmeat.Pulse.Tests;

public sealed class LoggingTests
{
    [Theory]
    [InlineData(PulseLevel.Trace)]
    [InlineData(PulseLevel.Debug)]
    [InlineData(PulseLevel.Info)]
    [InlineData(PulseLevel.Success)]
    [InlineData(PulseLevel.Warning)]
    [InlineData(PulseLevel.Error)]
    [InlineData(PulseLevel.Critical)]
    public async Task CapturesEveryEnabledLevel(PulseLevel level)
    {
        var memory = Pulse.CreateMemorySink();
        await using var log = Pulse.CreateLogger().MinimumLevel(PulseLevel.Trace).WriteTo(memory).Build("Catalog");
        log.Log(level, "Event {Id}", 42);
        log.Log(PulseLevel.None, "Disabled");
        var item = Assert.Single(memory.Events);
        Assert.Equal(level, item.Level);
        Assert.Equal("Catalog", item.Category);
        Assert.Equal("Event 42", item.Message);
        Assert.Equal("Event {Id}", item.MessageTemplate);
        Assert.Equal(42, item.Properties["Id"].GetInt32());
        Assert.NotEqual(Guid.Empty, item.Id);
    }

    [Fact]
    public async Task FiltersByLevelCategoryDestinationAndPredicate()
    {
        var one = Pulse.CreateMemorySink();
        var two = Pulse.CreateMemorySink();
        await using var log = Pulse.Create("Web", options =>
        {
            options.ForCategory("Web.DB", PulseLevel.Debug);
            options.ForCategory("Web.DB.Noisy", PulseLevel.Error);
            options.Filter = item => item.Message != "ignore";
            options.WriteTo.Memory(one);
            var target = options.WriteTo.Memory(two);
            target.MinimumLevel = PulseLevel.Warning;
            target.Filter = item => item.Category == "Web.DB.Query";
        });
        log.Trace("hidden");
        log.For("Web.DB.Query").Debug("match parent");
        log.For("Web.DB.Query").Warning("both");
        log.For("Web.DB.Noisy").Warning("overridden");
        log.For("Web.DBQuery").Debug("no dotted match");
        log.Info("ignore");
        log.Warning("only first");
        Assert.Equal(new[] { "match parent", "both", "only first" }, one.Events.Select(x => x.Message));
        Assert.Equal("both", Assert.Single(two.Events).Message);
    }

    [Fact]
    public async Task CapturesImmutableRedactedObjectsAndEscapesBraces()
    {
        var memory = Pulse.CreateMemorySink();
        await using var log = Pulse.Create(configure: options =>
        {
            options.Redact("Pin");
            options.RedactPattern(@"(?:secret-code)-\d+");
            options.WriteTo.Memory(memory);
        });
        var payload = new Dictionary<string, object?> { ["pin"] = 9999, ["User"] = "Олена", ["ApiKey"] = "private", ["Count"] = 4 };
        payload["Self"] = payload;
        log.Info("{{Run}} {Count:D4} {@Payload} {Password:D8} secret-code-13", 9, payload, 337);
        payload["Count"] = 99;
        var item = Assert.Single(memory.Events);
        Assert.Contains("{Run} 0009", item.Message);
        Assert.DoesNotContain("337", item.Message);
        Assert.DoesNotContain("9999", item.Message);
        Assert.DoesNotContain("secret-code-13", item.Message);
        Assert.DoesNotContain("private", item.Message);
        var fields = item.Properties["Payload"];
        Assert.Equal("Олена", fields.GetProperty("User").GetString());
        Assert.Equal(4, fields.GetProperty("Count").GetInt32());
        Assert.Equal("[REDACTED]", fields.GetProperty("pin").GetString());
        Assert.Equal("[Cycle]", fields.GetProperty("Self").GetString());
        Assert.Equal("[REDACTED]", item.Properties["Password"].GetString());
        Assert.DoesNotContain("secret-code-13", item.MessageTemplate);
    }

    [Fact]
    public async Task SecretFieldsAreSkippedBeforeGetterInvocation()
    {
        var memory = Pulse.CreateMemorySink();
        await using var log = Pulse.CreateLogger().WriteTo(memory).Build();
        var person = new Sensitive();
        log.Info("At {Password} and {@Person}", "never visible", person);
        var item = Assert.Single(memory.Events);
        Assert.False(person.Called);
        Assert.DoesNotContain("never visible", PulseEventJson.Serialize(item));
        Assert.Equal("[REDACTED]", item.Properties["Person"].GetProperty("Password").GetString());
        Assert.Equal("[Unavailable]", item.Properties["Person"].GetProperty("Broken").GetString());
    }

    [Fact]
    public async Task ScopeFlowsThroughAwaitAndOutOfOrderDisposalIsLocal()
    {
        var memory = Pulse.CreateMemorySink();
        await using var log = Pulse.CreateLogger().WriteTo(memory).Build();
        var enriched = log.With("Application", "Shop");
        var outer = log.BeginScope("Order", 18);
        using (log.BeginScope("CorrelationId", "request-18"))
        using (var activity = new Activity("test").SetIdFormat(ActivityIdFormat.W3C).Start())
        {
            await Task.Yield();
            enriched.Info("first");
            outer.Dispose();
            enriched.Info("second");
            Assert.Equal(activity.TraceId.ToHexString(), memory.Events[0].TraceId);
            Assert.Equal(activity.SpanId.ToHexString(), memory.Events[0].SpanId);
        }
        enriched.Info("third");
        Assert.Equal(18, memory.Events[0].Properties["Order"].GetInt32());
        Assert.Equal("request-18", memory.Events[0].CorrelationId);
        Assert.False(memory.Events[1].Properties.ContainsKey("Order"));
        Assert.Null(memory.Events[2].CorrelationId);
        Assert.All(memory.Events, item => Assert.Equal("Shop", item.Properties["Application"].GetString()));
    }

    [Fact]
    public async Task ExceptionsAndCallerMetadataDoNotLeakSecretsOrAbsoluteSourcePaths()
    {
        var memory = Pulse.CreateMemorySink();
        await using var log = Pulse.CreateLogger().WriteTo(memory).Build();
        log.LogCaller(PulseLevel.Info, "Metadata");
        Exception failure;
        try { throw new InvalidOperationException("password=private-token", new TimeoutException("AccessToken:secret-value")); }
        catch (Exception ex) { failure = ex; }
        log.Error(failure, "Operation failed");
        var metadata = memory.Events[0].Properties;
        Assert.Equal("LoggingTests.cs", metadata["SourceFile"].GetString());
        Assert.Equal(nameof(ExceptionsAndCallerMetadataDoNotLeakSecretsOrAbsoluteSourcePaths), metadata["CallerMember"].GetString());
        var exception = Assert.IsType<PulseException>(memory.Events[1].Exception);
        Assert.Equal("InvalidOperationException", exception.Type);
        Assert.Equal("password=[REDACTED]", exception.Message);
        Assert.Equal("AccessToken:[REDACTED]", Assert.Single(exception.Inner).Message);
        Assert.DoesNotContain("LoggingTests.cs", exception.StackTrace);
    }

    [Theory]
    [InlineData(PulseColorMode.Ansi16, "\u001b[")]
    [InlineData(PulseColorMode.Ansi256, "\u001b[38;5;")]
    [InlineData(PulseColorMode.TrueColor, "\u001b[38;2;")]
    public async Task ConsoleAppliesSelectedColorEncoding(PulseColorMode mode, string escape)
    {
        var writer = new StringWriter();
        await using var log = Pulse.Create("Worker", options =>
        {
            options.Console.Writer = writer;
            options.Console.Theme = PulseTheme.Nord;
            options.Console.ShowTimestamp = false;
            options.Console.ColorMode = mode;
            options.Console.Unicode = false;
            options.Console.Width = 35;
            options.Console.ErrorsToStandardError = true;
        });
        log.Error("Connection \u001b[8msecret hidden as text\u001b[0m\r\nsecond line");
        var text = writer.ToString();
        Assert.Contains(escape, text);
        Assert.Contains("x ERROR    [Worker]", text);
        Assert.Contains("↳", text);
        Assert.DoesNotContain("\u001b[8m", text);
        Assert.DoesNotContain('\r', text.Replace(Environment.NewLine, "", StringComparison.Ordinal));
    }

    [Fact]
    public async Task EmbeddedConsoleDefaultsToPlainAndHonorsMinimalOptions()
    {
        var writer = new StringWriter();
        await using var log = Pulse.Create(configure: options =>
        {
            options.Console.Writer = writer;
            options.Console.Theme = PulseTheme.Minimal;
        });
        log.Success("Вітаємо");
        Assert.Equal($"SUCCESS   Вітаємо{Environment.NewLine}", writer.ToString());
        Assert.Equal(13, PulseTheme.All.Count);
    }

    [Fact]
    public async Task CapturesAllConcurrentEventsWithBoundedWait()
    {
        var stream = new MemoryStream();
        await using var log = Pulse.Create(configure: setup =>
        {
            setup.WriteTo.Stream(stream, configure: options => { options.Capacity = 12; options.Overflow = PulseOverflow.Wait; });
        });
        await Task.WhenAll(Enumerable.Range(0, 6).Select(worker => Task.Run(() =>
        {
            for (var index = 0; index < 75; index++)
                log.Info("{Worker}:{Index}", worker, index);
        })));
        await log.FlushAsync();
        var jsonLines = Encoding.UTF8.GetString(stream.ToArray()).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(450, jsonLines.Length);
        Assert.Equal(450, jsonLines.Select(line => PulseEventJson.Deserialize(line).Id).Distinct().Count());
        Assert.Equal(new PulseDeliveryStats(0, 0, 0), log.DeliveryStats);
    }

    [Fact]
    public async Task LimitsObjectDepthAndPreservesJsonValues()
    {
        var memory = Pulse.CreateMemorySink(3);
        await using var log = Pulse.Create(configure: settings =>
        {
            settings.MaxValueDepth = 2;
            settings.MaxValueItems = 4;
            settings.WriteTo.Memory(memory);
        });
        using var document = JsonDocument.Parse("""{"a":[{"b":"c"},{"ApiKey":"secret"}],"password":"again"}""");
        log.Info("Object {@Value}", document.RootElement);
        var item = Assert.Single(memory.Events);
        var value = item.Properties["Value"];
        Assert.Equal("[Truncated]", value.GetProperty("a")[0].GetProperty("b").GetString());
        Assert.Equal("[REDACTED]", value.GetProperty("password").GetString());
        Assert.DoesNotContain("again", item.Message);
    }

    private sealed class Sensitive
    {
        public bool Called;
        public string Password { get { Called = true; return "private"; } }
        public string Broken => throw new InvalidOperationException();
    }
}
