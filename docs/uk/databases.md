# Логування в SQLite

Установіть `Sunmeat.Pulse.SQLite`. Він записує пакети в транзакціях, використовує параметри SQL, перевіряє ідентифікатор таблиці й зберігає повний JSON події разом з окремими стовпцями. Ідентифікатори подій утворюють первинний ключ. Пулом з’єднань керує офіційний Microsoft.Data.Sqlite.

```csharp
await using var logger = Pulse.Create(configure: options =>
{
    var sink = options.WriteTo.SQLite("logs/events.sqlite", sqlite =>
    {
        sqlite.CreateTable = true;
        sqlite.RetentionDays = 30;
    });
    sink.RetryCount = 2;
    sink.FallbackTo.File("logs/emergency.jsonl");
});
logger.Success("Stored event {Id}", 18);
await logger.FlushAsync();
```

Створіть батьківський каталог до відкриття бази. Для нового файлу явно дозвольте створення схеми. Наявна таблиця має відповідати схемі провайдера. Автоматичне видалення рядків діє лише за налаштованого терміну зберігання. SQL Server, PostgreSQL, MySQL, MariaDB, MongoDB і Redis не входять у підготовлений реліз.
