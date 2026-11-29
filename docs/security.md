# Security and privacy

The default logger has no network destination or telemetry. Pulse masks configured structured keys case-insensitively before building messages and delivering events. Common sensitive assignments in text are masked. Custom regex rules have timeouts, and a timeout masks the affected string. Arbitrary strings can still carry secrets that the configured rules cannot identify.

```csharp
Pulse.Configure(options =>
{
    options.Redact("RecoveryCode");
    options.RedactPattern(@"sample-secret-\d+");
});
```

Console output removes unsafe controls and visually separates multiline records. JSONL writes escaped JSON, CSV and TSV neutralize common formula triggers, SQLite parameterizes values, and HTML places untrusted content into text nodes. Treat imported logs as data from a different trust boundary. Local paths, callbacks, custom output templates, and remote endpoints are application-owned configuration. Use trusted directories and appropriate access controls.
