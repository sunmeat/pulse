using System.Text.Json;

namespace Sunmeat.Pulse;

public static partial class Pulse
{
    /// <summary>Applies the Pulse section of a bounded JSON configuration file.</summary>
    public static void ConfigureFromJson(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > 64 * 1024)
            throw new InvalidDataException("The Pulse configuration exceeds 64 KiB.");
        using var json = JsonDocument.Parse(stream, new JsonDocumentOptions { MaxDepth = 12 });
        if (!json.RootElement.TryGetProperty("Pulse", out var config) || config.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("A Pulse configuration section is required.");

        Configure(options =>
        {
            if (config.TryGetProperty("MinimumLevel", out var level))
                options.MinimumLevel = Parse<PulseLevel>(level);
            if (config.TryGetProperty("Application", out var application))
                options.Application = application.GetString();
            if (config.TryGetProperty("Environment", out var environment))
                options.Environment = environment.GetString();
            if (config.TryGetProperty("Console", out var console))
            {
                if (console.TryGetProperty("Theme", out var theme))
                {
                    if (!PulseTheme.All.TryGetValue(theme.GetString() ?? "", out var palette))
                        throw new InvalidDataException("Unknown terminal theme in the Pulse configuration.");
                    options.Console.Theme = palette;
                }
                if (console.TryGetProperty("ShowTimestamp", out var timestamp))
                    options.Console.ShowTimestamp = timestamp.GetBoolean();
                if (console.TryGetProperty("ShowIcons", out var icons))
                    options.Console.ShowIcons = icons.GetBoolean();
                if (console.TryGetProperty("ShowCategory", out var category))
                    options.Console.ShowCategory = category.GetBoolean();
                if (!console.TryGetProperty("Enabled", out var enabled) || enabled.GetBoolean())
                    options.WriteTo.Console();
                else if (!config.TryGetProperty("File", out _))
                    options.MinimumLevel = PulseLevel.None;
            }
            if (config.TryGetProperty("File", out var file))
            {
                if (!file.TryGetProperty("Path", out var destination) || string.IsNullOrWhiteSpace(destination.GetString()))
                    throw new InvalidDataException("A file path is required in the Pulse configuration.");
                options.WriteTo.File(destination.GetString()!, settings =>
                {
                    if (file.TryGetProperty("Rolling", out var rolling))
                        settings.Rolling = Parse<RollingInterval>(rolling);
                    if (file.TryGetProperty("RetentionDays", out var days))
                        settings.RetentionDays = days.GetInt32();
                    if (file.TryGetProperty("MaxFileSize", out var bytes))
                        settings.MaxFileSize = bytes.GetInt64();
                    if (file.TryGetProperty("CompressArchives", out var compress))
                        settings.CompressArchives = compress.GetBoolean();
                });
            }
        });
    }

    private static T Parse<T>(JsonElement value) where T : struct, Enum =>
        Enum.TryParse<T>(value.GetString(), ignoreCase: true, out var parsed) && Enum.IsDefined(parsed)
            ? parsed : throw new InvalidDataException("Unknown enum value in the Pulse configuration.");
}
