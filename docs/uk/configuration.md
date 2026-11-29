# Налаштування

`Pulse.Configure` повністю замінює налаштування. Попередній конвеєр завершує прийняті події, а нові канали з чергою чекають на це перед відкриттям ресурсів. За відсутності явно вибраних каналів використовується термінал. Зареєструйте один або кілька каналів, щоб керувати доставкою.

```csharp
await using var log = Pulse.CreateLogger()
    .MinimumLevel(PulseLevel.Debug)
    .WriteToConsole()
    .WriteToFile("logs/app.jsonl")
    .Build("Catalog");
log.Info("Loaded {Count} rows", 42);
```

Викличте `Pulse.ConfigureFromJson("appsettings.json")`, щоб прочитати секцію Pulse з довіреного файлу. Підтримуються мінімальний рівень, назви застосунку й середовища, базові параметри термінала й один файл. Для явного оновлення викличте метод знову.

```json
{
  "Pulse": {
    "MinimumLevel": "Debug",
    "Console": { "Theme": "Nord", "ShowCategory": true },
    "File": { "Path": "logs/app.jsonl", "Rolling": "Day", "RetentionDays": 30 }
  }
}
```
