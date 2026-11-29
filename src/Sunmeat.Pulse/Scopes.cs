using System.Collections.Immutable;
using System.Text.Json;

namespace Sunmeat.Pulse;

internal static class Scopes
{
    private static readonly AsyncLocal<Frame?> Current = new();
    private sealed record Frame(Lease Token, ImmutableDictionary<string, JsonElement> Values, Frame? Parent);

    public static IDisposable Begin(ImmutableDictionary<string, JsonElement> values)
    {
        var token = new Lease();
        var count = 0;
        for (var frame = Current.Value; frame is not null; frame = frame.Parent)
        {
            if (++count >= 64)
                throw new InvalidOperationException("Pulse supports up to 64 nested scopes.");
        }
        Current.Value = new Frame(token, values, Current.Value);
        return token;
    }

    public static IEnumerable<KeyValuePair<string, JsonElement>> Values() =>
        Current.Value is { } current ? Enumerate(current) : [];

    private static IEnumerable<KeyValuePair<string, JsonElement>> Enumerate(Frame current)
    {
        var frames = new Stack<Frame>();
        for (Frame? frame = current; frame is not null; frame = frame.Parent)
            frames.Push(frame);
        foreach (var frame in frames)
        {
            foreach (var value in frame.Values)
                yield return value;
        }
    }

    private sealed class Lease : IDisposable
    {
        public void Dispose() => Current.Value = Remove(Current.Value, this);

        private static Frame? Remove(Frame? frame, Lease token)
        {
            if (frame is null || frame.Token == token)
                return frame?.Parent;
            var parent = Remove(frame.Parent, token);
            return parent == frame.Parent ? frame : frame with { Parent = parent };
        }
    }
}
