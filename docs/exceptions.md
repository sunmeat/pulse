# Exception snapshots

```csharp
Pulse.Error(new TimeoutException("Inventory service timed out"),
    "Could not refresh item {Id}", 42);
```

Pulse records type, redacted message, stack frames without source paths, and bounded inner and aggregate exceptions. Exception data and arbitrary exception properties are outside the snapshot. A disposable `Pulse.CaptureUnhandledExceptions()` subscription opts into runtime notifications. The handler does not alter termination or mark unobserved tasks as observed. A process ending abruptly may lose queued events.
