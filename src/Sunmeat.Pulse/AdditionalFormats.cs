using System.Formats.Cbor;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Tomlyn;
using Tomlyn.Model;

namespace Sunmeat.Pulse;

internal static class AdditionalFormats
{
    public static string Toml(IReadOnlyList<PulseEvent> events)
    {
        var rows = new TomlTableArray();
        foreach (var item in events)
        {
            var row = new TomlTable
            {
                ["id"] = item.Id.ToString("D"),
                ["timestamp"] = item.Timestamp.ToString("O", CultureInfo.InvariantCulture),
                ["level"] = item.Level.ToString(),
                ["message"] = item.Message,
                ["event_json"] = PulseEventJson.Serialize(item)
            };
            if (item.Category is { } category)
                row["category"] = category;
            rows.Add(row);
        }
        var root = new TomlTable { ["events"] = rows.Count == 0 ? new TomlArray() : rows };
        return TomlSerializer.Serialize(root);
    }

    public static byte[] Cbor(IReadOnlyList<PulseEvent> events)
    {
        var output = new CborWriter(CborConformanceMode.Strict);
        output.WriteStartArray(events.Count);
        foreach (var item in events)
        {
            using var document = JsonDocument.Parse(PulseEventJson.Serialize(item));
            Write(output, document.RootElement);
        }
        output.WriteEndArray();
        return output.Encode();
    }

    private static void Write(CborWriter output, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                var properties = value.EnumerateObject().ToArray();
                output.WriteStartMap(properties.Length);
                foreach (var property in properties)
                {
                    output.WriteTextString(property.Name);
                    Write(output, property.Value);
                }
                output.WriteEndMap();
                break;
            case JsonValueKind.Array:
                output.WriteStartArray(value.GetArrayLength());
                foreach (var child in value.EnumerateArray())
                    Write(output, child);
                output.WriteEndArray();
                break;
            case JsonValueKind.Number:
                WriteNumber(output, value.GetRawText());
                break;
            case JsonValueKind.String:
                output.WriteTextString(value.GetString()!);
                break;
            case JsonValueKind.True:
            case JsonValueKind.False:
                output.WriteBoolean(value.GetBoolean());
                break;
            default:
                output.WriteNull();
                break;
        }
    }

    private static void WriteNumber(CborWriter writer, string text)
    {
        if (text.Length > 128)
            throw new InvalidDataException("A numeric literal exceeds the CBOR export limit.");
        if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var signed) && text != "-0")
        {
            writer.WriteInt64(signed);
            return;
        }
        if (ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var unsigned))
        {
            writer.WriteUInt64(unsigned);
            return;
        }
        var delimiter = text.AsSpan().IndexOfAny('e', 'E');
        var head = delimiter < 0 ? text : text[..delimiter];
        var exponent = delimiter < 0 ? 0 : int.Parse(text.AsSpan(delimiter + 1), CultureInfo.InvariantCulture);
        var point = head.IndexOf('.');
        var mantissa = BigInteger.Parse(head.Replace(".", "", StringComparison.Ordinal), CultureInfo.InvariantCulture);
        if (mantissa.IsZero && text.StartsWith('-'))
        {
            writer.WriteDouble(-0.0);
            return;
        }
        if (point < 0 && exponent == 0)
        {
            writer.WriteBigInteger(mantissa);
            return;
        }

        if (point >= 0)
            exponent = checked(exponent - (head.Length - point - 1));
        writer.WriteTag(CborTag.DecimalFraction);
        writer.WriteStartArray(2);
        writer.WriteInt32(exponent);
        if (mantissa >= long.MinValue && mantissa <= long.MaxValue)
            writer.WriteInt64((long)mantissa);
        else
            writer.WriteBigInteger(mantissa);
        writer.WriteEndArray();
    }
}
