# Queued delivery

Each asynchronous destination runs its own bounded queue and worker. File, network, and database sinks batch pending events. Console, debugger output, and the built-in memory buffer normally write immediately. This makes the default console useful without an explicit flush.

| Policy | Full queue behavior |
| --- | --- |
| DropNewest | Discards the incoming event |
| DropOldest | Evicts the oldest queued event |
| PrioritizeSeverity | Evicts a lower-severity queued event, or drops the incoming event |
| Wait | Blocks this caller until there is room |
| Fallback | Offers the incoming event to a separate bounded fallback |

Flush waits for events ahead of each destination's barrier, then requests a destination flush. Cancellation stops waiting but does not discard accepted work. Shutdown stops acceptance and drains queues. `DisposeAsync` for an independent logger shuts it down. Category views share their parent's lifecycle.

Retries and fallbacks may duplicate partially accepted batches. `DeliveryStats` counts drops, failed writes, and recoveries. `StrictDelivery` causes flush and shutdown to report loss. Queue and file data can be lost on abrupt termination or power loss. Keep callback durations bounded. An explicitly configured Wait sink can apply backpressure to the calling thread.
