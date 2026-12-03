# Testing

Test projects: Sunmeat.Pulse.Tests and Sunmeat.Pulse.IntegrationTests. Run `dotnet test -c Release` from the solution root. Review [CI](../.github/workflows/ci.yml) for the actual matrix. Regression priorities: redaction, sink failures, concurrency, rotation and shutdown. Use deterministic fixtures, isolated temporary resources and sanitized data. Record environment, commands and failures; keep performance tests separate in `Sunmeat.Pulse.Benchmarks`.
