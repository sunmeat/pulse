# Власні канали виведення

Реалізуйте `IPulseSink.WriteAsync` і зареєструйте фабрику незалежних каналів. Життєвий цикл включає ініціалізацію, пакетний запис, скидання й асинхронне звільнення. Виклики одного каналу послідовні. Після помилки ініціалізацію можна повторити.

```csharp
await using var log = Pulse.Create(configure: options =>
    options.WriteTo.Sink("Sample", () => new SampleSink(),
        sink => sink.MinimumLevel = PulseLevel.Warning));
log.Warning("Needs review");

sealed class SampleSink : IPulseSink
{
    public ValueTask WriteAsync(PulseEvent item, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Console.WriteLine(item.Id);
        return ValueTask.CompletedTask;
    }
}
```

Додайте резервний канал через `sink.FallbackTo.Sink(factory)` або `File(path)`. Канали отримують уже замасковані знімки. Для помилок каналу використовуйте окрему діагностику. Рекурсивне логування Pulse з callback пригнічується.
