using System.Text.Json;

namespace Sunmeat.Pulse.Tests;

public sealed class GlobalTests : IAsyncLifetime
{
    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await Pulse.ShutdownAsync();
        Pulse.Configure(_ => { });
    }

    [Fact]
    public async Task ReconfiguringADestinationDrainsItsOldResourceBeforeOpeningTheSamePath()
    {
        var directory = Directory.CreateTempSubdirectory("pulse-reconfigure-").FullName;
        var path = Path.Combine(directory, "shared.jsonl");
        try
        {
            Pulse.Configure(options =>
            {
                options.StrictDelivery = true;
                options.WriteTo.File(path).Overflow = PulseOverflow.Wait;
            });
            var category = Pulse.For<GlobalTests>();
            for (var i = 0; i < 130; i++)
                category.Info("Old {Index}", i);

            Pulse.Configure(options =>
            {
                options.StrictDelivery = true;
                options.WriteTo.File(path).Overflow = PulseOverflow.Wait;
            });
            for (var i = 0; i < 70; i++)
                category.Info("New {Index}", i);
            await Pulse.FlushAsync().WaitAsync(TimeSpan.FromSeconds(10));
            await Pulse.ShutdownAsync();

            var events = Pulse.Read(path).ToArray();
            Assert.Equal(200, events.Length);
            Assert.StartsWith("Old", events[129].Message);
            Assert.StartsWith("New", events[130].Message);
            Assert.All(events, entry => Assert.Equal(typeof(GlobalTests).FullName, entry.Category));
        }
        finally
        {
            await Pulse.ShutdownAsync();
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task SupportsExplicitJsonConfigurationAndScopedEvents()
    {
        var directory = Directory.CreateTempSubdirectory("pulse-settings-").FullName;
        var log = Path.Combine(directory, "app.jsonl");
        var options = Path.Combine(directory, "appsettings.json");
        try
        {
            await File.WriteAllTextAsync(options, JsonSerializer.Serialize(new
            {
                Pulse = new { MinimumLevel = "Debug", File = new { Path = log } }
            }));
            Pulse.ConfigureFromJson(options);
            using (Pulse.BeginScope("TestRun", 15))
                Pulse.Debug("configured");
            Pulse.MinimumLevel = PulseLevel.Warning;
            Pulse.Info("filtered");
            Pulse.Warning("retained");
            await Pulse.ShutdownAsync();

            var events = Pulse.Read(log).ToArray();
            Assert.Equal(new[] { "configured", "retained" }, events.Select(item => item.Message));
            Assert.Equal(15, events[0].Properties["TestRun"].GetInt32());
            Assert.False(events[1].Properties.ContainsKey("TestRun"));
        }
        finally
        {
            await Pulse.ShutdownAsync();
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task ElapsedLoggingReportsFailuresWithoutSuccessAndUsesNeutralDisposableTiming()
    {
        var memory = Pulse.CreateMemorySink();
        Pulse.Configure(options => options.WriteTo.Memory(memory));
        using (Pulse.Measure("Disposable"))
            await Task.Yield();
        await Pulse.MeasureAsync("Successful", () => Task.CompletedTask);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Pulse.MeasureAsync("Failed", () => Task.FromException(new InvalidOperationException("Failure"))));
        Assert.Equal(new[] { PulseLevel.Info, PulseLevel.Success, PulseLevel.Error }, memory.Events.Select(item => item.Level));
        Assert.Contains("Disposable took", memory.Events[0].Message);
        Assert.Contains("Successful completed", memory.Events[1].Message);
        Assert.Contains("Failed failed", memory.Events[2].Message);
    }

    [Fact]
    public async Task SnapshotsKeepUnicodeAndMaskSecretsForRandomInputs()
    {
        var memory = Pulse.CreateMemorySink(256);
        await using var log = Pulse.CreateLogger().WriteTo(memory).Build();
        var random = new Random(744);
        string[] unicode = ["ї", "🎛", "水", "α", "e\u0301", " "];
        for (var i = 0; i < 200; i++)
        {
            var value = string.Concat(Enumerable.Range(0, random.Next(1, 30)).Select(_ => unicode[random.Next(unicode.Length)]));
            var password = $"private-{random.Next()}";
            log.Info("Value {Value} {@Data}", value, new Dictionary<string, object?>
            {
                [i % 2 == 0 ? "PASSWORD" : "Pa\u001bssword"] = password,
                ["Visible"] = value
            });
            var item = memory.Events[^1];
            Assert.Equal(value, item.Properties["Value"].GetString());
            Assert.DoesNotContain(password, PulseEventJson.Serialize(item));
            Assert.DoesNotContain('\u001b', item.Message);
            Assert.Equal(value, item.Properties["Data"].GetProperty("Visible").GetString());
        }
    }
}
