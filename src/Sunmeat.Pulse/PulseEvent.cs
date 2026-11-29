using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sunmeat.Pulse;

/// <summary>Severity ordering used by filters and destinations.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<PulseLevel>))]
public enum PulseLevel
{
    /// <summary>Fine-grained diagnostics.</summary>
    Trace,
    /// <summary>Debugging information.</summary>
    Debug,
    /// <summary>General application events.</summary>
    Info,
    /// <summary>Successful operations.</summary>
    Success,
    /// <summary>Potential problems.</summary>
    Warning,
    /// <summary>Operation failures.</summary>
    Error,
    /// <summary>Critical failures.</summary>
    Critical,
    /// <summary>Disables logging.</summary>
    None
}

/// <summary>A bounded snapshot of an exception and its causes.</summary>
public sealed record PulseException(string Type, string Message, string? StackTrace, ImmutableArray<PulseException> Inner);

/// <summary>An immutable, redacted snapshot shared across destinations.</summary>
public sealed record PulseEvent(
    Guid Id,
    DateTimeOffset Timestamp,
    PulseLevel Level,
    string Message,
    string MessageTemplate,
    string? Category,
    string? Application,
    string? Environment,
    string? MachineName,
    int ProcessId,
    int ThreadId,
    string? TraceId,
    string? SpanId,
    string? CorrelationId,
    ImmutableDictionary<string, JsonElement> Properties,
    PulseException? Exception);

/// <summary>Serializes events using the same representation as JSON Lines.</summary>
public static class PulseEventJson
{
    /// <summary>Serializes one event.</summary>
    public static string Serialize(PulseEvent value) => JsonSerializer.Serialize(value, PulseJsonContext.Default.PulseEvent);

    /// <summary>Serializes a batch as a UTF-8 JSON array.</summary>
    public static byte[] SerializeBatch(IReadOnlyList<PulseEvent> events) =>
        JsonSerializer.SerializeToUtf8Bytes(events, PulseJsonContext.Default.IReadOnlyListPulseEvent);

    /// <summary>Reads one JSON Lines event.</summary>
    public static PulseEvent Deserialize(string value) =>
        JsonSerializer.Deserialize(value, PulseJsonContext.Default.PulseEvent) is
        { Message: not null, MessageTemplate: not null, Properties: not null, Level: >= PulseLevel.Trace and < PulseLevel.None } item
            ? item : throw new JsonException("Invalid Pulse event.");
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, MaxDepth = 32,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(PulseEvent))]
[JsonSerializable(typeof(IReadOnlyList<PulseEvent>))]
[JsonSerializable(typeof(ImmutableDictionary<string, JsonElement>))]
[JsonSerializable(typeof(JsonElement))]
internal sealed partial class PulseJsonContext : JsonSerializerContext;
