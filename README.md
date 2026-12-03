![Sunmeat.Pulse logo](https://raw.githubusercontent.com/sunmeat/pulse/main/docs/pulse.png)

# Sunmeat.Pulse

**Feel the heartbeat of your application.**

Pulse is a modern, beautiful, and extensible logging library for .NET.

Log to the terminal, files, SQLite, and HTTP endpoints through a single intuitive API.

[![NuGet](https://img.shields.io/nuget/v/Sunmeat.Pulse?label=NuGet)](https://www.nuget.org/packages/Sunmeat.Pulse)
[![CI](https://github.com/sunmeat/pulse/actions/workflows/ci.yml/badge.svg)](https://github.com/sunmeat/pulse/actions/workflows/ci.yml)
[![MIT](https://img.shields.io/badge/license-MIT-blue)](https://github.com/sunmeat/pulse/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8%20%7C%209%20%7C%2010%20%7C%2011-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![Support development](https://img.shields.io/badge/Support_development-EA4AAA?logo=githubsponsors&logoColor=white)](https://sunmeat.dev/support)

[Українська](https://github.com/sunmeat/pulse/blob/main/README.uk.md)

## Install

Current release: **1.0.0**. Install from NuGet or build and install locally.

```shell
dotnet add package Sunmeat.Pulse --version 1.0.0
dotnet add package Sunmeat.Pulse
```

Pulse targets .NET **8, 9, 10, and 11**. [Compatibility](https://github.com/sunmeat/pulse/blob/main/docs/compatibility.md) · [Local installation and publishing](https://github.com/sunmeat/pulse/blob/main/docs/publishing.md)

## Quick start

```csharp
using Sunmeat.Pulse;

Pulse.Info("Application started");
Pulse.Success("Database connected");
Pulse.Warning("Memory running low");
Pulse.Error("Connection failed");
```

No configuration required. [Getting started](https://github.com/sunmeat/pulse/blob/main/docs/getting-started.md)

![Sunmeat.Pulse terminal output](https://raw.githubusercontent.com/sunmeat/pulse/main/docs/screenshots/console-default.png)

## Terminal output and themes

Pulse uses aligned levels, local timestamps, categories, and Unicode icons by default. It detects color support, honors `NO_COLOR`, and uses plain output under redirection. Available themes are Default, Minimal, Modern, Neon, Retro, Monochrome, Dracula, Nord, Solarized, Matrix, Cyberpunk, Pastel, and Ocean.

```csharp
Pulse.Configure(options => options.Console.Theme = PulseTheme.Nord);
Pulse.Header("Inventory sync");
Pulse.Panel("Three orders are ready", "Orders");
```

The Playground demonstrates the themes, tables, inspection, timing, and live progress. [Themes](https://github.com/sunmeat/pulse/blob/main/docs/console-themes.md) · [Terminal tools](https://github.com/sunmeat/pulse/blob/main/docs/terminal-tools.md)

## Structured logging, context, and exceptions

```csharp
var log = Pulse.For("Orders").With("Application", "Store");
using (log.BeginScope("OrderId", 42))
{
    log.Info("Read order for {User}", "Olena");
    log.Error(new TimeoutException(), "Inventory service timed out");
}
```

Events retain message templates, redacted snapshots, and `Activity` trace context. Secret keys are masked before delivery. [Structured logging](https://github.com/sunmeat/pulse/blob/main/docs/structured-logging.md) · [Context](https://github.com/sunmeat/pulse/blob/main/docs/context.md) · [Exceptions](https://github.com/sunmeat/pulse/blob/main/docs/exceptions.md) · [Security](https://github.com/sunmeat/pulse/blob/main/docs/security.md)

## Files, rotation, and offline reports

```csharp
await using var log = Pulse.Create(configure: options =>
{
    options.WriteTo.File("logs/app.jsonl", file =>
    {
        file.Rolling = RollingInterval.Day;
        file.RetentionDays = 30;
        file.CompressArchives = true;
    });
});
log.Success("Processed {Count} orders", 42);
await log.FlushAsync();
```

Append formats include text, JSON Lines, CSV, and TSV. Export complete JSON, XML, YAML, TOML, HTML, Markdown, and CBOR documents. HTML reports provide offline search, level and category filters, a timeline, theme switching, and filtered JSONL export. [File formats](https://github.com/sunmeat/pulse/blob/main/docs/file-formats.md) · [Rotation](https://github.com/sunmeat/pulse/blob/main/docs/file-rotation.md) · [Reports](https://github.com/sunmeat/pulse/blob/main/docs/html-reports.md)

![Sunmeat.Pulse offline HTML report](https://raw.githubusercontent.com/sunmeat/pulse/main/docs/screenshots/html-report.png)

## Destinations and asynchronous logging

The core ships console, file, memory, debugger/trace, stream, and callback destinations. SQLite and HTTP run in optional packages. Queued sinks have independent bounded buffers, batch delivery, flush and shutdown, retries, and fallback. [SQLite](https://github.com/sunmeat/pulse/blob/main/docs/databases.md) · [HTTP](https://github.com/sunmeat/pulse/blob/main/docs/remote-logging.md) · [Delivery](https://github.com/sunmeat/pulse/blob/main/docs/async-logging.md) · [Custom sinks](https://github.com/sunmeat/pulse/blob/main/docs/custom-sinks.md)

## .NET integration and tools

| Package | Provides |
| --- | --- |
| `Sunmeat.Pulse` | Logger, terminal tools, document exports, and file destinations |
| `Sunmeat.Pulse.SQLite` | Transactional SQLite batches and optional retention |
| `Sunmeat.Pulse.Http` | HTTP batches with GZip, retry limits, and Retry-After |
| `Sunmeat.Pulse.Extensions.Logging` | Standard logging provider and scopes |
| `Sunmeat.Pulse.AspNetCore` | Request completion logging with endpoint route patterns |
| `Sunmeat.Pulse.Cli` | .NET 10 tool for viewing, searching, summarizing, and exporting JSONL |

Configure the provider with `builder.Logging.AddPulse()` and request logging with `app.UsePulseRequestLogging()`. Pulse can also be configured through code, a fluent builder, or a JSON file. [ASP.NET Core](https://github.com/sunmeat/pulse/blob/main/docs/aspnetcore.md) · [Configuration](https://github.com/sunmeat/pulse/blob/main/docs/configuration.md) · [CLI](https://github.com/sunmeat/pulse/blob/main/docs/cli.md)

## Performance and limits

BenchmarkDotNet measures disabled calls, event capture, enqueueing, and file flushes. Document exports enforce resource limits. Delivery is bounded and retries can produce duplicates. The core is independent of Prism. Direct Prism Binary support, additional providers, and notification integrations are tracked separately. [Benchmarks](https://github.com/sunmeat/pulse/blob/main/docs/benchmarks.md) · [Prism](https://github.com/sunmeat/pulse/blob/main/docs/prism.md) · [Notifications](https://github.com/sunmeat/pulse/blob/main/docs/notifications.md)

## Architecture and contributions

**Minimum code. Maximum clarity.** A shared immutable event flows through filters to independent destinations. The core makes no network requests by default. [Architecture](https://github.com/sunmeat/pulse/blob/main/docs/architecture.md) · [Contributing](https://github.com/sunmeat/pulse/blob/main/CONTRIBUTING.md) · [MIT license](https://github.com/sunmeat/pulse/blob/main/LICENSE)

---

## Sunmeat ecosystem

Independent .NET libraries with a shared philosophy: simple APIs, modularity and open source.

| Library | Purpose | NuGet / Status |
| --- | --- | --- |
| [Sunmeat.Prism](https://github.com/sunmeat/prism) | Serialization and format conversion | [NuGet](https://www.nuget.org/packages/Sunmeat.Prism) |
| [Sunmeat.Pulse](https://github.com/sunmeat/pulse) **(this project)** | Structured logging | [NuGet](https://www.nuget.org/packages/Sunmeat.Pulse) |
| [Sunmeat.Nexus](https://github.com/sunmeat/nexus) | HTTP requests and API communication | [NuGet](https://www.nuget.org/packages/Sunmeat.Nexus) |
| [Sunmeat.Lens](https://github.com/sunmeat/lens) | Code analysis and architecture visualization | [NuGet](https://www.nuget.org/packages/Sunmeat.Lens) · [Roslyn](https://www.nuget.org/packages/Sunmeat.Lens.Roslyn) · [Raster](https://www.nuget.org/packages/Sunmeat.Lens.Raster) |
| [Sunmeat.Guard](https://github.com/sunmeat/guard) | Validation and argument checks | [NuGet](https://www.nuget.org/packages/Sunmeat.Guard) |
| [Sunmeat.Diff](https://github.com/sunmeat/diff) | Data comparison and patches | [NuGet](https://www.nuget.org/packages/Sunmeat.Diff) |
| [Sunmeat.Morph](https://github.com/sunmeat/morph) | Object mapping and transformation | [NuGet](https://www.nuget.org/packages/Sunmeat.Morph) |
| [Sunmeat.Forge](https://github.com/sunmeat/forge) | Synthetic data and test fixtures | [NuGet](https://www.nuget.org/packages/Sunmeat.Forge) |
| [Sunmeat.Signal](https://github.com/sunmeat/signal) | Multichannel notifications | [NuGet](https://www.nuget.org/packages/Sunmeat.Signal) · [Extensions.DependencyInjection](https://www.nuget.org/packages/Sunmeat.Signal.Extensions.DependencyInjection) |
| [Sunmeat.Vault](https://github.com/sunmeat/vault) | Cryptography and secret storage | [NuGet](https://www.nuget.org/packages/Sunmeat.Vault) |
| [Sunmeat.Portal](https://github.com/sunmeat/portal) | File systems, storage and backups | [NuGet](https://www.nuget.org/packages/Sunmeat.Portal/) |
| [Sunmeat.Scribe](https://github.com/sunmeat/scribe) | Document generation and processing | In development |
| [Sunmeat.Flux](https://github.com/sunmeat/flux) | In-process Mediator, CQRS and Event Bus | In development |
| [Sunmeat.Synapse](https://github.com/sunmeat/synapse) | Unified AI API and model routing | In development |

[All published packages](https://www.nuget.org/profiles/sunmeat) · [Ecosystem website](https://sunmeat.dev/)

---

## ❤️ Support the project

Sunmeat.Pulse is free, open-source software created and maintained by an independent developer.

If Pulse saves you time, simplifies debugging, or becomes a valuable part of your projects, consider supporting its continued development.

Your support helps fund the following work.

- New features, logging destinations, and file formats.
- Performance improvements and optimizations.
- Beautiful terminal themes and diagnostic tools.
- Documentation, examples, and automated tests.
- Long-term maintenance and compatibility.
- New open-source .NET libraries and developer tools.

Every contribution, regardless of its size, makes a difference.

[![Support development](https://img.shields.io/badge/Support_development-EA4AAA?style=for-the-badge&logo=githubsponsors&logoColor=white)](https://sunmeat.dev/support)
[![Patreon](https://img.shields.io/badge/Patreon-000000?style=for-the-badge&logo=patreon&logoColor=white)](https://www.patreon.com/sunmeat)
[![Monobank](https://img.shields.io/badge/Monobank-181717?style=for-the-badge&logoColor=white)](https://send.monobank.ua/2YRyvEGWAn)
[![Star on GitHub](https://img.shields.io/badge/Star_on_GitHub-181717?style=for-the-badge&logo=github&logoColor=white)](https://github.com/sunmeat/pulse)
[![Developer website](https://img.shields.io/badge/sunmeat.dev-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)](https://sunmeat.dev/)

You can also support the project by starring the repository, reporting issues, contributing code, or sharing Pulse with other developers.


---

**Built with curiosity. Shared with the community.**

Copyright © 2026 Oleksandr Zahoruiko · [sunmeat.dev](https://sunmeat.dev/)
