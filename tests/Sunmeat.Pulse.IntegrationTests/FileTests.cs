using System.Formats.Cbor;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Tomlyn;
using Tomlyn.Model;

namespace Sunmeat.Pulse.IntegrationTests;

public sealed class FileTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("pulse-test-").FullName;

    [Theory]
    [InlineData("log")]
    [InlineData("jsonl")]
    [InlineData("json")]
    [InlineData("xml")]
    [InlineData("yaml")]
    [InlineData("toml")]
    [InlineData("csv")]
    [InlineData("tsv")]
    [InlineData("html")]
    [InlineData("md")]
    [InlineData("cbor")]
    public async Task ProducesValidAppendFilesAndAtomicSnapshots(string extension)
    {
        var path = Path.Combine(directory, "events." + extension);
        await using var logger = Pulse.Create("Orders", options =>
        {
            options.StrictDelivery = true;
            options.WriteTo.File(path);
        });
        logger.Info("Привіт {Id}", 21);
        logger.Warning("Multiline, \"quoted\"\n<test>\u001b[31m");
        await logger.FlushAsync();
        Assert.True(File.Exists(path));
        await logger.ShutdownAsync();

        switch (extension)
        {
            case "jsonl":
                Assert.Equal(new[] { PulseLevel.Info, PulseLevel.Warning }, Pulse.Read(path).Select(item => item.Level));
                break;
            case "json":
                using (var doc = JsonDocument.Parse(await File.ReadAllTextAsync(path)))
                    Assert.Equal(2, doc.RootElement.GetArrayLength());
                break;
            case "xml":
                var xml = XDocument.Load(path);
                Assert.Equal(2, xml.Root!.Elements("event").Count());
                Assert.Equal("Привіт 21", xml.Root!.Elements("event").First().Element("message")?.Value);
                break;
            case "cbor":
                var reader = new CborReader(await File.ReadAllBytesAsync(path), CborConformanceMode.Strict);
                Assert.Equal(2, reader.ReadStartArray());
                reader.SkipValue();
                reader.SkipValue();
                reader.ReadEndArray();
                Assert.Equal(0, reader.BytesRemaining);
                break;
            case "toml":
                var toml = TomlSerializer.Deserialize<TomlTable>(await File.ReadAllTextAsync(path));
                Assert.Equal(2, Assert.IsType<TomlTableArray>(toml!["events"]).Count);
                break;
            case "yaml":
                var yaml = await File.ReadAllLinesAsync(path);
                Assert.Equal("---", yaml[0]);
                Assert.All(yaml[1..], line => Assert.NotEmpty(PulseEventJson.Deserialize(line[2..]).Message));
                break;
            case "html":
                var html = await File.ReadAllTextAsync(path);
                Assert.Contains("Content-Security-Policy", html);
                Assert.Contains("application/json", html);
                Assert.Contains("level", html);
                Assert.DoesNotContain("<test>", html);
                break;
            case "csv":
                var csv = await File.ReadAllTextAsync(path);
                Assert.StartsWith("Timestamp,Level,Category,Message,", csv);
                Assert.Contains("Multiline, \"\"quoted\"\"\n<test>", csv);
                break;
            case "tsv":
                Assert.Contains(@"\n<test>", await File.ReadAllTextAsync(path));
                break;
            case "md":
                Assert.Contains(@"\<test\>", await File.ReadAllTextAsync(path));
                break;
            default:
                Assert.Contains(@"\n<test>", await File.ReadAllTextAsync(path));
                break;
        }
        Assert.Equal(new PulseDeliveryStats(0, 0, 0), logger.DeliveryStats);
    }

    [Fact]
    public async Task NeutralizesSpreadsheetFormulasAndHtmlScriptInjection()
    {
        var path = Path.Combine(directory, "events.jsonl");
        await using (var logger = Pulse.CreateLogger().WriteToFile(path).Build())
        {
            logger.Info(" =1+1");
            logger.Error("</script><script>alert(123)</script>");
        }

        var csv = Path.Combine(directory, "events.csv");
        var html = Path.Combine(directory, "events.html");
        await Pulse.ExportAsync(path, csv);
        await Pulse.ExportAsync(path, html, new PulseExportOptions { Ukrainian = true });
        Assert.Contains("\"' =1+1\"", await File.ReadAllTextAsync(csv));
        var report = await File.ReadAllTextAsync(html);
        Assert.Contains("<html lang=\"uk\">", report);
        Assert.DoesNotContain("<script>alert", report);
        Assert.Contains(@"\u003C/script\u003E", report);
        Assert.DoesNotContain("https://", report);
    }

    [Fact]
    public async Task PreservesPreviousReportWhenInputBoundsAreExceeded()
    {
        var source = Path.Combine(directory, "events.jsonl");
        await using (var logger = Pulse.CreateLogger().WriteToFile(source).Build())
        {
            logger.Info("One");
            logger.Info("Two");
        }
        var target = Path.Combine(directory, "export.html");
        await File.WriteAllTextAsync(target, "keep");
        await Assert.ThrowsAsync<InvalidDataException>(() => Pulse.ExportAsync(source, target, new PulseExportOptions { MaxEvents = 1 }));
        await Assert.ThrowsAsync<InvalidDataException>(() => Pulse.ExportAsync(source, target, new PulseExportOptions { MaxInputCharacters = 4 }));
        Assert.Throws<InvalidDataException>(() => Pulse.Read(source, maxLineCharacters: 4).ToList());
        Assert.Equal("keep", await File.ReadAllTextAsync(target));
        Assert.Empty(Directory.EnumerateFiles(directory, "*.tmp"));
        var messages = new List<string>();
        await foreach (var item in Pulse.ReadAsync(source))
            messages.Add(item.Message);
        Assert.Equal(new[] { "One", "Two" }, messages);
    }

    [Fact]
    public async Task ReopensExistingJsonLinesAndRepairsInterruptedTail()
    {
        var path = Path.Combine(directory, "events.jsonl");
        await using (var log = Pulse.CreateLogger().WriteToFile(path).Build())
            log.Info("before restart");

        await File.AppendAllTextAsync(path, "{\"timestamp\":", Encoding.UTF8);
        await using (var log = Pulse.CreateLogger().WriteToFile(path).Build())
            log.Info("after restart");
        Assert.Equal(new[] { "before restart", "after restart" }, Pulse.Read(path).Select(item => item.Message));
    }

    [Fact]
    public async Task WholeDocumentRebuildsFromJournalAfterRestart()
    {
        var path = Path.Combine(directory, "report.json");
        await using (var log = Pulse.CreateLogger().WriteToFile(path).Build())
            log.Info("first");
        await using (var log = Pulse.CreateLogger().WriteToFile(path).Build())
            log.Info("second");
        using var report = JsonDocument.Parse(await File.ReadAllTextAsync(path));
        Assert.Equal(2, report.RootElement.GetArrayLength());
        var journal = path + ".pulse.jsonl";
        Assert.Equal(new[] { "first", "second" }, Pulse.Read(journal).Select(item => item.Message));
    }

    [Fact]
    public async Task SizeRollingGzipAndRetentionLeaveUnrelatedFilesUntouched()
    {
        var path = Path.Combine(directory, "logs.log");
        var unrelated = Path.Combine(directory, "logs-2026-11-29.log");
        await File.WriteAllTextAsync(unrelated, "keep");
        await using var log = Pulse.Create(configure: options =>
        {
            options.StrictDelivery = true;
            options.WriteTo.File(path, file =>
            {
                file.Rolling = RollingInterval.Day;
                file.MaxFileSize = 145;
                file.MaxFileCount = 2;
                file.CompressArchives = true;
            });
        });
        for (var i = 0; i < 5; i++)
            log.Info("Row {Value} {Text}", i, new string('p', 60));
        await log.FlushAsync();
        await log.ShutdownAsync();
        Assert.Equal("keep", await File.ReadAllTextAsync(unrelated));
        var files = Directory.GetFiles(directory, "logs.pulse.*");
        Assert.Equal(2, files.Length);
        var archive = Assert.Single(files, file => file.EndsWith(".gz", StringComparison.Ordinal));
        using var reader = new StreamReader(new GZipStream(File.OpenRead(archive), CompressionMode.Decompress));
        Assert.Contains("Row 3", await reader.ReadToEndAsync());
        Assert.Contains("Row 4", await File.ReadAllTextAsync(Assert.Single(files, file => file.EndsWith(".log", StringComparison.Ordinal))));
    }

    [Fact]
    public void BoundedPathsRejectTraversalAndInvalidSettings()
    {
        Assert.Throws<ArgumentException>(() => Pulse.Create(configure: options =>
            options.WriteTo.File(Path.Combine(directory, "..", "outside.log"), settings => settings.AllowedDirectory = directory)));
        Assert.Throws<ArgumentException>(() => Pulse.Create(configure: options =>
            options.WriteTo.File(Path.Combine(directory, "report.xml"), settings => settings.Rolling = RollingInterval.Day)));
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);
}
