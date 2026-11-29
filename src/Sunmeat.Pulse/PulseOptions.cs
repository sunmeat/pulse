using System.Text.RegularExpressions;

namespace Sunmeat.Pulse;

/// <summary>Behavior when a destination's queue is full.</summary>
public enum PulseOverflow
{
    /// <summary>Drops the incoming event.</summary>
    DropNewest,
    /// <summary>Discards the oldest queued event.</summary>
    DropOldest,
    /// <summary>Blocks the caller until space is available.</summary>
    Wait,
    /// <summary>Admits an incoming event by evicting a lower-severity event.</summary>
    PrioritizeSeverity,
    /// <summary>Tries the bounded fallback destination.</summary>
    Fallback
}

/// <summary>Delivery counters since this logger was configured.</summary>
public sealed record PulseDeliveryStats(long Dropped, long Failed, long Recovered);

/// <summary>A sanitized diagnostic about a destination failure or overflow.</summary>
public sealed record PulseDiagnostic(string Destination, string Operation, string? ExceptionType);

/// <summary>Raised by flush in strict delivery mode.</summary>
public sealed class PulseDeliveryException() : Exception("One or more Pulse events could not be delivered. Inspect the delivery counters.");

/// <summary>Global options and destination registration for a logger.</summary>
public sealed class PulseOptions
{
    private readonly Dictionary<string, PulseLevel> categories = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> secrets = new([
        "Password", "AccessToken", "RefreshToken", "ApiKey", "Authorization", "Secret", "PrivateKey", "CreditCard"
    ], StringComparer.OrdinalIgnoreCase);
    private readonly List<Regex> expressions = [];

    /// <summary>Minimum enabled severity.</summary>
    public PulseLevel MinimumLevel { get; set; } = PulseLevel.Info;
    /// <summary>Terminal appearance for registered console destinations.</summary>
    public PulseConsoleOptions Console { get; } = new();
    /// <summary>Registers destinations.</summary>
    public PulseDestinations WriteTo { get; } = new();
    /// <summary>Optional application name.</summary>
    public string? Application { get; set; }
    /// <summary>Optional environment name.</summary>
    public string? Environment { get; set; }
    /// <summary>Includes the machine name in events.</summary>
    public bool IncludeMachineName { get; set; }
    /// <summary>Rejects events after their properties have been captured and redacted.</summary>
    public Func<PulseEvent, bool>? Filter { get; set; }
    /// <summary>Receives sanitized diagnostics on the delivery thread.</summary>
    public Action<PulseDiagnostic>? Diagnostics { get; set; }
    /// <summary>Makes flush report any unhandled delivery failure or drop.</summary>
    public bool StrictDelivery { get; set; }
    /// <summary>Maximum depth of destructured values.</summary>
    public int MaxValueDepth { get; set; } = 5;
    /// <summary>Maximum elements retained per value or scope.</summary>
    public int MaxValueItems { get; set; } = 32;
    /// <summary>Maximum characters retained per string.</summary>
    public int MaxStringLength { get; set; } = 4096;
    /// <summary>Replacement used for secret values.</summary>
    public string Mask { get; set; } = "[REDACTED]";

    /// <summary>Sets a case-insensitive category threshold, matching exact names or dotted descendants.</summary>
    public void ForCategory(string category, PulseLevel minimumLevel)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(category);
        ArgumentOutOfRangeException.ThrowIfNegative((int)minimumLevel);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((int)minimumLevel, (int)PulseLevel.None);
        categories[category] = minimumLevel;
    }

    /// <summary>Masks a property name at any nesting depth.</summary>
    public void Redact(string property)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(property);
        secrets.Add(property);
    }

    /// <summary>Masks pattern matches in messages, exceptions and string property values.</summary>
    public void RedactPattern(string pattern)
    {
        if (expressions.Count >= 32)
            throw new InvalidOperationException("Pulse supports up to 32 redaction patterns.");
        expressions.Add(new Regex(pattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250)));
    }

    internal bool IsCategoryEnabled(string? category, PulseLevel level, PulseLevel minimum)
    {
        if (category is not null && categories.Count != 0)
        {
            var path = category;
            while (true)
            {
                if (categories.TryGetValue(path, out var threshold))
                    return level >= threshold;
                var split = path.LastIndexOf('.');
                if (split < 0)
                    break;
                path = path[..split];
            }
        }
        return level >= minimum;
    }

    internal PulseOptions Freeze()
    {
        if (MinimumLevel is < PulseLevel.Trace or > PulseLevel.None ||
            MaxValueDepth is < 1 or > 12 || MaxValueItems is < 1 or > 128 ||
            MaxStringLength is < 1 or > 65536 || string.IsNullOrEmpty(Mask) || Mask.Length > 128)
            throw new ArgumentException("Invalid Pulse options.");
        var snapshot = new PulseOptions
        {
            MinimumLevel = MinimumLevel,
            Application = Application,
            Environment = Environment,
            IncludeMachineName = IncludeMachineName,
            Filter = Filter,
            Diagnostics = Diagnostics,
            StrictDelivery = StrictDelivery,
            MaxValueDepth = MaxValueDepth,
            MaxValueItems = MaxValueItems,
            MaxStringLength = MaxStringLength,
            Mask = Mask
        };
        foreach (var entry in categories)
            snapshot.categories.Add(entry.Key, entry.Value);
        snapshot.secrets.UnionWith(secrets);
        snapshot.expressions.AddRange(expressions);
        return snapshot;
    }

    internal bool IsSecret(string name) => secrets.Contains(name);
    internal IEnumerable<Regex> Patterns => expressions;
}
