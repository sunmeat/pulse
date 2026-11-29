# Compatibility

Library packages include net8.0, net9.0, net10.0 and net11.0 targets. The .NET CLI tool, Playground and benchmarks run on .NET 10. The local suite covers all four library targets on Linux x64. GitHub Actions runs the solution on Ubuntu, Windows and macOS with all target runtimes. The matrix status records the verified runs.

Console, library and Generic Host scenarios use the common logging APIs. The integration test runs a real ASP.NET Core Minimal API on loopback. WPF, WinForms, Avalonia, MAUI and Blazor-specific host behavior has not been exercised. Reflection used for arbitrary object inspection can require preservation under trimming. Native AOT has not been verified. [.NET targets and platforms in CI](https://github.com/sunmeat/pulse/actions/workflows/ci.yml)
