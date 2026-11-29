# Structured logging

Named placeholders bind argument values in order. Captured values keep their types, and events retain the message and the template. Use doubled braces for literals and `{Name:format}` for scalar formatting. `{@Name}` is supported for readable object intent. Pulse captures ordinary complex arguments as bounded structures, too.

```csharp
Pulse.Info("Order {OrderId:D4} accepted for {@Customer}", 42,
    new { Name = "Olena", ApiKey = "example-only" });
```

Snapshots contain public fields, readable properties, collections, and string-keyed dictionaries. Secret keys are checked before reflected getters run. Cycles, excessive depth, and unavailable getters use diagnostic placeholders. The original argument objects are released after capture, so mutation cannot change queued events.
