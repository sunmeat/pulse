# Початок роботи

Установіть основний пакет після публікації або зберіть його з репозиторію. Логер за замовчуванням виводить у термінал події рівня Info та вище. Статичний API не потребує налаштування. [Публікація та локальне встановлення](publishing.md)

```csharp
using Sunmeat.Pulse;

Pulse.Info("Application started");
Pulse.Success("Connected to {Service}", "Inventory");
Pulse.Error(new TimeoutException(), "Inventory request failed");
```

Використовуйте `Pulse.For<T>()` для категорії спільного логера. Створюйте окремий логер для компонента з власними каналами виведення. Завершуйте його асинхронно, щоб дочекатися запису черги.

```csharp
await using var logger = Pulse.Create("Inventory", options =>
    options.WriteTo.File("logs/app.jsonl"));
logger.Info("Loaded {Count} items", 42);
await logger.FlushAsync();
```

Запустіть інтерактивні приклади командою `dotnet run --project examples/Pulse.Playground -c Release`. У меню є теми термінала, файли, локальна база SQLite і власні канали.
