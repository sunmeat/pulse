# Context and scopes

`With` snapshots a value at enrichment time. Scopes flow across asynchronous calls and are merged from outer to inner. Logger context is applied after scope values, and event properties win on name collisions.

```csharp
var logger = Pulse.For("Checkout").With("Region", "UA");
using (logger.BeginScope("CorrelationId", "sample-request"))
    logger.Info("Order accepted");
```

Pulse captures W3C trace and span IDs from `Activity.Current` and correlation from a property or activity baggage. Timestamp, process ID, thread ID, and category are included automatically. Application, environment, and machine name are configurable. `LogCaller` adds the member, source file name, and line number without an absolute path.
