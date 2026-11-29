using System.Buffers;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Sunmeat.Pulse;

internal sealed partial class EventCapture(PulseOptions options)
{
    private static readonly ConcurrentDictionary<Type, MemberInfo[]> Members = new();
    private readonly HashSet<object> active = new(ReferenceEqualityComparer.Instance);
    private int remaining = 1024;
    private int remainingText = options.MaxStringLength * 16;

    [GeneratedRegex("""(?i)(?<key>\b(?:password|access[_-]?token|refresh[_-]?token|api[_-]?key|authorization|secret|private[_-]?key|credit[_-]?card)\b["']?\s*[:=]\s*)(?:Bearer\s+[^\s,;]+|"[^"]*"|'[^']*'|[^\s,;]+)""",
        RegexOptions.CultureInvariant, 250)]
    private static partial Regex SensitiveAssignment();

    [GeneratedRegex(@"\x1b(?:\[[0-?]*[ -/]*[@-~]|\][^\x07\x1b]*(?:\x07|\x1b\\))", RegexOptions.CultureInvariant, 250)]
    private static partial Regex TerminalEscape();

    public string Text(string text)
    {
        if (text.Length > options.MaxStringLength)
            text = text[..options.MaxStringLength] + "…";
        try
        {
            if (text.Contains('\x1b'))
                text = TerminalEscape().Replace(text, "");
            if (text.AsSpan().IndexOfAny(':', '=') >= 0)
                text = SensitiveAssignment().Replace(text, match => match.Groups["key"].Value + options.Mask);
            foreach (var pattern in options.Patterns)
                text = pattern.Replace(text, _ => options.Mask);
            return StripControls(text.Length > options.MaxStringLength ? text[..options.MaxStringLength] + "…" : text);
        }
        catch (RegexMatchTimeoutException)
        {
            return options.Mask;
        }
    }

    public int TextLimit => options.MaxStringLength;

    public bool IsSecret(string name) => options.IsSecret(name) || options.IsSecret(Key(name));

    public string Key(string key) => StripControls(key.Length > 256 ? key[..256] : key);

    public JsonElement Value(string key, object? value)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using var writer = new Utf8JsonWriter(buffer);
        Write(writer, key, value, 0);
        writer.Flush();
        using var document = JsonDocument.Parse(buffer.WrittenMemory);
        return document.RootElement.Clone();
    }

    public PulseException Exception(Exception exception, int depth = 0)
    {
        var inner = ImmutableArray.CreateBuilder<PulseException>();
        if (depth < Math.Min(options.MaxValueDepth, 4) && remaining-- > 0)
        {
            if (exception is AggregateException aggregate)
            {
                foreach (var item in aggregate.InnerExceptions.Take(Math.Min(8, options.MaxValueItems)))
                    inner.Add(Exception(item, depth + 1));
            }
            else if (exception.InnerException is { } cause)
            {
                inner.Add(Exception(cause, depth + 1));
            }
        }
        var stack = new StackTrace(exception, fNeedFileInfo: false).ToString();
        return new(exception.GetType().Name, BoundedText(exception.Message), stack.Length == 0 ? null : BoundedText(stack),
            inner.ToImmutable());
    }

    public string Render(JsonElement element, object? source, string? format)
    {
        if (element.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
            return element.GetRawText();
        if (format is { Length: > 0 } && SafeFormat(format) && source is IFormattable formatted && IsScalar(source))
        {
            try { return BoundedText(formatted.ToString(format, CultureInfo.InvariantCulture) ?? ""); }
            catch (FormatException) { }
        }
        return element.ValueKind == JsonValueKind.String ? element.GetString()! : element.GetRawText();
    }

    private static bool SafeFormat(string format)
    {
        if (format.Length > 64)
            return false;
        if (format.Length > 1 && char.IsAsciiLetter(format[0]) &&
            format.AsSpan(1).IndexOfAnyExceptInRange('0', '9') < 0)
        {
            return int.TryParse(format.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var precision) &&
                precision <= 64;
        }
        return true;
    }

    private void Write(Utf8JsonWriter writer, string key, object? value, int depth)
    {
        if (IsSecret(key))
        {
            writer.WriteStringValue(options.Mask);
            return;
        }
        if (remaining-- <= 0 || depth > options.MaxValueDepth)
        {
            writer.WriteStringValue("[Truncated]");
            return;
        }

        switch (value)
        {
            case null:
                writer.WriteNullValue();
                return;
            case JsonElement element:
                WriteElement(writer, element, depth);
                return;
            case string text:
                writer.WriteStringValue(BoundedText(text));
                return;
            case bool boolean:
                writer.WriteBooleanValue(boolean);
                return;
            case byte number: writer.WriteNumberValue(number); return;
            case sbyte number: writer.WriteNumberValue(number); return;
            case short number: writer.WriteNumberValue(number); return;
            case ushort number: writer.WriteNumberValue(number); return;
            case int number: writer.WriteNumberValue(number); return;
            case uint number: writer.WriteNumberValue(number); return;
            case long number: writer.WriteNumberValue(number); return;
            case ulong number: writer.WriteNumberValue(number); return;
            case decimal number: writer.WriteNumberValue(number); return;
            case double number when double.IsFinite(number): writer.WriteNumberValue(number); return;
            case float number when float.IsFinite(number): writer.WriteNumberValue(number); return;
        }

        if (IsScalar(value))
        {
            writer.WriteStringValue(BoundedText(Convert.ToString(value, CultureInfo.InvariantCulture) ?? ""));
            return;
        }

        if (!active.Add(value))
        {
            writer.WriteStringValue("[Cycle]");
            return;
        }

        try
        {
            if (value is IDictionary dictionary)
            {
                writer.WriteStartObject();
                try
                {
                    var count = 0;
                    foreach (DictionaryEntry item in dictionary)
                    {
                        if (count++ >= options.MaxValueItems || remaining <= 0)
                            break;
                        if (item.Key is not string name)
                            continue;
                        writer.WritePropertyName(Key(name));
                        Write(writer, name, item.Value, depth + 1);
                    }
                }
                catch (Exception ex) when (IsCaptureFailure(ex)) { }
                writer.WriteEndObject();
            }
            else if (value is IEnumerable sequence)
            {
                writer.WriteStartArray();
                try
                {
                    foreach (var item in sequence.Cast<object?>().Take(options.MaxValueItems))
                    {
                        if (remaining <= 0)
                            break;
                        Write(writer, "", item, depth + 1);
                    }
                }
                catch (Exception ex) when (IsCaptureFailure(ex)) { }
                writer.WriteEndArray();
            }
            else
            {
                writer.WriteStartObject();
                foreach (var member in Members.GetOrAdd(value.GetType(), Describe).Take(options.MaxValueItems))
                {
                    if (remaining <= 0)
                        break;
                    object? item = null;
                    if (!options.IsSecret(member.Name))
                    {
                        try { item = member is FieldInfo field ? field.GetValue(value) : ((PropertyInfo)member).GetValue(value); }
                        catch (Exception ex) when (IsCaptureFailure(ex)) { item = "[Unavailable]"; }
                    }
                    writer.WritePropertyName(Key(member.Name));
                    Write(writer, member.Name, item, depth + 1);
                }
                writer.WriteEndObject();
            }
        }
        finally
        {
            active.Remove(value);
        }
    }

    private void WriteElement(Utf8JsonWriter writer, JsonElement element, int depth)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var member in element.EnumerateObject().Take(options.MaxValueItems))
                {
                    if (remaining <= 0)
                        break;
                    writer.WritePropertyName(Key(member.Name));
                    Write(writer, member.Name, member.Value, depth + 1);
                }
                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in element.EnumerateArray().Take(options.MaxValueItems))
                {
                    if (remaining <= 0)
                        break;
                    Write(writer, "", item, depth + 1);
                }
                writer.WriteEndArray();
                break;
            case JsonValueKind.String:
                writer.WriteStringValue(BoundedText(element.GetString()!));
                break;
            case JsonValueKind.Number when element.GetRawText().Length > 128:
                writer.WriteStringValue("[Truncated numeric value]");
                break;
            case JsonValueKind.Undefined:
                writer.WriteNullValue();
                break;
            default:
                element.WriteTo(writer);
                break;
        }
    }

    private string BoundedText(string value)
    {
        if (remainingText <= 0)
            return "[Truncated]";
        var text = Text(value);
        if (text.Length > remainingText)
        {
            remainingText = 0;
            return "[Truncated]";
        }
        remainingText -= text.Length;
        return text;
    }

    internal static string StripControls(string value)
    {
        for (var i = 0; i < value.Length; i++)
        {
            if (Unsafe(value[i]) || Unpaired(value, i))
            {
                var buffer = new StringBuilder(value.Length);
                buffer.Append(value.AsSpan(0, i));
                for (; i < value.Length; i++)
                {
                    if (Unpaired(value, i))
                        buffer.Append('�');
                    else if (!Unsafe(value[i]))
                        buffer.Append(value[i]);
                }
                return buffer.ToString();
            }
        }
        return value;
    }

    private static bool Unpaired(string value, int i) =>
        char.IsHighSurrogate(value[i]) && (i + 1 == value.Length || !char.IsLowSurrogate(value[i + 1])) ||
        char.IsLowSurrogate(value[i]) && (i == 0 || !char.IsHighSurrogate(value[i - 1]));

    private static bool Unsafe(char c) => char.IsControl(c) && c is not ('\n' or '\t') ||
        c is '\u202a' or '\u202b' or '\u202c' or '\u202d' or '\u202e' or '\u2066' or '\u2067' or '\u2068' or '\u2069';

    private static bool IsScalar(object value) => value is char or sbyte or byte or short or ushort or int or uint or long or ulong or decimal or double or float or Half or Int128 or UInt128 or
        Enum or Guid or DateTime or DateTimeOffset or DateOnly or TimeOnly or TimeSpan or Uri;

    private static MemberInfo[] Describe(Type type) => type.GetMembers(BindingFlags.Instance | BindingFlags.Public)
        .Where(member => member is FieldInfo { FieldType.IsByRefLike: false } ||
            member is PropertyInfo { GetMethod.IsPublic: true, PropertyType.IsByRefLike: false } property &&
            property.GetIndexParameters().Length == 0 && !property.PropertyType.IsByRef)
        .OrderBy(member => member.Name, StringComparer.Ordinal)
        .ToArray();

    internal static bool IsCaptureFailure(Exception ex) => ex is not (OutOfMemoryException or StackOverflowException or AccessViolationException);
}

internal static class Templates
{
    public static string Render(string template, object?[] args, EventCapture capture,
        ImmutableDictionary<string, JsonElement>.Builder properties)
    {
        if (args.Length == 0 && !template.Contains('{') && !template.Contains('}'))
            return capture.Text(template);

        var output = new StringBuilder(template.Length);
        var argument = 0;
        for (var position = 0; position < template.Length && output.Length <= capture.TextLimit; position++)
        {
            var character = template[position];
            if (character is '{' or '}' && position + 1 < template.Length && template[position + 1] == character)
            {
                output.Append(character);
                position++;
            }
            else if (character == '{' && argument < args.Length &&
                TryParse(template, position, out var end, out var name, out var format))
            {
                var value = args[argument++];
                var snapshot = capture.Value(name, value);
                properties[capture.Key(name)] = snapshot;
                output.Append(capture.Render(snapshot, value,
                    capture.IsSecret(name) ? null : format));
                position = end;
            }
            else
            {
                output.Append(character);
            }
        }
        return capture.Text(output.ToString());
    }

    public static bool TryRenderNamed(string template, ImmutableDictionary<string, JsonElement>.Builder values,
        EventCapture capture, out string rendered)
    {
        rendered = "";
        var output = new StringBuilder(Math.Min(template.Length, capture.TextLimit));
        var bound = false;
        for (var i = 0; i < template.Length && output.Length <= capture.TextLimit; i++)
        {
            var c = template[i];
            if (c is '{' or '}' && i + 1 < template.Length && template[i + 1] == c)
            {
                output.Append(c);
                i++;
            }
            else if (c == '{' && TryParse(template, i, out var end, out var name, out var format) &&
                     values.TryGetValue(name, out var value))
            {
                output.Append(capture.Render(value, NumericValue(value), capture.IsSecret(name) ? null : format));
                i = end;
                bound = true;
            }
            else
            {
                output.Append(c);
            }
        }
        if (bound)
            rendered = capture.Text(output.ToString());
        return bound;
    }

    private static object? NumericValue(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Number)
            return null;
        if (value.TryGetInt64(out var integer))
            return integer;
        return value.TryGetDecimal(out var number) ? number : null;
    }

    private static bool TryParse(string template, int start, out int end, out string name, out string? format)
    {
        var distance = template.AsSpan(start + 1).IndexOfAny('{', '}');
        end = distance < 0 ? -1 : start + 1 + distance;
        name = "";
        format = null;
        if (end <= start + 1 || template[end] != '}' || end - start > 128)
            return false;
        var spec = template.AsSpan(start + 1, end - start - 1);
        if (spec[0] is '@' or '$')
            spec = spec[1..];
        var split = spec.IndexOf(':');
        var key = split < 0 ? spec : spec[..split];
        if (key.IsEmpty)
            return false;
        foreach (var c in key)
        {
            if (!(char.IsLetterOrDigit(c) || c is '_' or '.' or '-'))
                return false;
        }
        name = key.ToString();
        if (split >= 0)
            format = spec[(split + 1)..].ToString();
        return true;
    }
}
