# SQLite logging

Install `Sunmeat.Pulse.SQLite`. It writes each batch inside a transaction, uses parameterized values, validates table identifiers, and stores the complete event JSON beside selected columns. Event IDs form a primary key. The official Microsoft.Data.Sqlite provider handles connection pooling.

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

Create the parent directory before opening the database. Enable schema creation explicitly for a new file. Existing tables must match the schema in the provider. Retention deletes rows only if configured. SQL Server, PostgreSQL, MySQL, MariaDB, MongoDB, and Redis are outside the prepared release.
