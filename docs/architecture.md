# Architecture

`Pulse` owns a replaceable global pipeline. An independent `PulseLogger` owns a separate pipeline, while category views share one. Filtering precedes event capture. The capture layer builds an immutable, redacted event before delivery. A destination can write synchronously or own a serialized bounded worker with ordered flush barriers.

File sinks own file handles and selected rotation policies. Document sinks journal in JSONL and atomically replace snapshots. Format-specific code translates captured events without revisiting application objects. Host, database, and HTTP features live in optional packages. Core dependencies provide TOML and CBOR export support. The CLI consumes the public library API.

Console and memory sinks are thread-safe. Custom destination hooks run serially on their worker. Filter and diagnostic callbacks can run on different threads. Configuration delegates and sink factories should be quick, and factories should create independently owned resources.
