![Логотип Sunmeat.Pulse](https://raw.githubusercontent.com/sunmeat/pulse/main/docs/pulse.png)

# Sunmeat.Pulse

**Відчуйте пульс свого застосунку.**

Pulse — сучасна, красива та розширювана бібліотека логування для .NET.

Записуйте події в термінал, файли, SQLite і віддалені HTTP-сервіси через єдиний API.

[![NuGet](https://img.shields.io/nuget/v/Sunmeat.Pulse?label=NuGet)](https://www.nuget.org/packages/Sunmeat.Pulse)
[![CI](https://github.com/sunmeat/pulse/actions/workflows/ci.yml/badge.svg)](https://github.com/sunmeat/pulse/actions/workflows/ci.yml)
[![MIT](https://img.shields.io/badge/license-MIT-blue)](https://github.com/sunmeat/pulse/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8%20%7C%209%20%7C%2010%20%7C%2011-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![Підтримати розробку](https://img.shields.io/badge/Support_development-EA4AAA?logo=githubsponsors&logoColor=white)](https://sunmeat.dev/support)

[English](https://github.com/sunmeat/pulse/blob/main/README.md)

## Встановлення

Підготовлена версія — **1.0.0**. Ці команди стануть доступні в публічному джерелі після публікації. Пакети також можна зібрати й установити локально.

```shell
dotnet add package Sunmeat.Pulse --version 1.0.0
dotnet add package Sunmeat.Pulse
```

Pulse підтримує .NET **8, 9, 10 та 11**. [Сумісність](https://github.com/sunmeat/pulse/blob/main/docs/uk/compatibility.md) · [Локальне встановлення й публікація](https://github.com/sunmeat/pulse/blob/main/docs/uk/publishing.md)

## Швидкий старт

```csharp
using Sunmeat.Pulse;

Pulse.Info("Application started");
Pulse.Success("Database connected");
Pulse.Warning("Memory running low");
Pulse.Error("Connection failed");
```

Налаштування не потрібне. [Початок роботи](https://github.com/sunmeat/pulse/blob/main/docs/uk/getting-started.md)

![Виведення Sunmeat.Pulse у терміналі](https://raw.githubusercontent.com/sunmeat/pulse/main/docs/screenshots/console-default.png)

## Виведення в термінал і теми

За замовчуванням Pulse вирівнює рівні, показує місцевий час, категорії та значки Unicode. Він визначає підтримку кольорів, враховує `NO_COLOR` і виводить звичайний текст у разі перенаправлення. Доступні теми Default, Minimal, Modern, Neon, Retro, Monochrome, Dracula, Nord, Solarized, Matrix, Cyberpunk, Pastel і Ocean.

```csharp
Pulse.Configure(options => options.Console.Theme = PulseTheme.Nord);
Pulse.Header("Inventory sync");
Pulse.Panel("Three orders are ready", "Orders");
```

Playground демонструє теми, таблиці, огляд об’єктів, вимірювання часу й індикатори прогресу. [Теми](https://github.com/sunmeat/pulse/blob/main/docs/uk/console-themes.md) · [Інструменти термінала](https://github.com/sunmeat/pulse/blob/main/docs/uk/terminal-tools.md)

## Структуровані логи, контекст і винятки

```csharp
var log = Pulse.For("Orders").With("Application", "Store");
using (log.BeginScope("OrderId", 42))
{
    log.Info("Read order for {User}", "Olena");
    log.Error(new TimeoutException(), "Inventory service timed out");
}
```

Події зберігають шаблони повідомлень, знімки з маскуванням і контекст трасування `Activity`. Чутливі ключі маскуються перед передаванням. [Структуровані логи](https://github.com/sunmeat/pulse/blob/main/docs/uk/structured-logging.md) · [Контекст](https://github.com/sunmeat/pulse/blob/main/docs/uk/context.md) · [Винятки](https://github.com/sunmeat/pulse/blob/main/docs/uk/exceptions.md) · [Безпека](https://github.com/sunmeat/pulse/blob/main/docs/uk/security.md)

## Файли, ротація й офлайн-звіти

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

Послідовно записуйте текст, JSON Lines, CSV і TSV. Експортуйте цілісні документи JSON, XML, YAML, TOML, HTML, Markdown і CBOR. HTML-звіти підтримують офлайн-пошук, фільтри за рівнем і категорією, часову шкалу, перемикання теми й експорт відібраних подій у JSONL. [Формати](https://github.com/sunmeat/pulse/blob/main/docs/uk/file-formats.md) · [Ротація](https://github.com/sunmeat/pulse/blob/main/docs/uk/file-rotation.md) · [Звіти](https://github.com/sunmeat/pulse/blob/main/docs/uk/html-reports.md)

![Офлайн-звіт Sunmeat.Pulse](https://raw.githubusercontent.com/sunmeat/pulse/main/docs/screenshots/html-report.png)

## Канали виведення й асинхронне логування

Основний пакет включає термінал, файл, пам’ять, виведення через Trace, потік і зворотний виклик. SQLite та HTTP доступні в окремих пакетах. Канали з чергою мають незалежні обмежені буфери, пакетний запис, скидання, завершення, повторні спроби й резервні канали. [SQLite](https://github.com/sunmeat/pulse/blob/main/docs/uk/databases.md) · [HTTP](https://github.com/sunmeat/pulse/blob/main/docs/uk/remote-logging.md) · [Доставка](https://github.com/sunmeat/pulse/blob/main/docs/uk/async-logging.md) · [Власні канали](https://github.com/sunmeat/pulse/blob/main/docs/uk/custom-sinks.md)

## Інтеграція з .NET та інструменти

| Пакет | Можливості |
| --- | --- |
| `Sunmeat.Pulse` | Логер, інструменти термінала, експорт документів і файлові канали |
| `Sunmeat.Pulse.SQLite` | Транзакційний запис у SQLite та опціональне очищення |
| `Sunmeat.Pulse.Http` | HTTP-пакети з GZip, обмеженням повторів і Retry-After |
| `Sunmeat.Pulse.Extensions.Logging` | Стандартний провайдер логування та області контексту |
| `Sunmeat.Pulse.AspNetCore` | Логування завершення запитів із шаблонами маршрутів |
| `Sunmeat.Pulse.Cli` | Інструмент .NET 10 для перегляду, пошуку, підрахунку й експорту JSONL |

Налаштуйте провайдер через `builder.Logging.AddPulse()`, а логування запитів через `app.UsePulseRequestLogging()`. Pulse також можна налаштувати кодом, через компактний API конструктора або JSON-файл. [ASP.NET Core](https://github.com/sunmeat/pulse/blob/main/docs/uk/aspnetcore.md) · [Налаштування](https://github.com/sunmeat/pulse/blob/main/docs/uk/configuration.md) · [CLI](https://github.com/sunmeat/pulse/blob/main/docs/uk/cli.md)

## Швидкодія й обмеження

BenchmarkDotNet вимірює вимкнені виклики, створення подій, постановку в чергу та скидання файлів. Експорт документів має обмеження ресурсів. Обсяг черги обмежений, а повторні спроби можуть створити дублікати. Ядро незалежне від Prism. Пряма підтримка Prism Binary, додаткові провайдери й сповіщення відстежуються окремо. [Бенчмарки](https://github.com/sunmeat/pulse/blob/main/docs/uk/benchmarks.md) · [Prism](https://github.com/sunmeat/pulse/blob/main/docs/uk/prism.md) · [Сповіщення](https://github.com/sunmeat/pulse/blob/main/docs/uk/notifications.md)

## Архітектура й внески

**Мінімум коду. Максимум ясності.** Спільна незмінна подія проходить фільтри й надходить до незалежних каналів виведення. Ядро за замовчуванням не виконує мережевих запитів. [Архітектура](https://github.com/sunmeat/pulse/blob/main/docs/uk/architecture.md) · [Участь у розробці](https://github.com/sunmeat/pulse/blob/main/CONTRIBUTING.md) · [Ліцензія MIT](https://github.com/sunmeat/pulse/blob/main/LICENSE)

---

## Екосистема Sunmeat

Незалежні бібліотеки .NET зі спільною філософією: простий API, модульність і відкритий код.

| Бібліотека | Призначення | NuGet / Статус |
| --- | --- | --- |
| [Sunmeat.Prism](https://github.com/sunmeat/prism) | Серіалізація та перетворення форматів | [NuGet](https://www.nuget.org/packages/Sunmeat.Prism) |
| [Sunmeat.Pulse](https://github.com/sunmeat/pulse) **(цей проєкт)** | Структуроване логування | [NuGet](https://www.nuget.org/packages/Sunmeat.Pulse) |
| [Sunmeat.Nexus](https://github.com/sunmeat/nexus) | HTTP-запити та взаємодія з API | [NuGet](https://www.nuget.org/packages/Sunmeat.Nexus) |
| [Sunmeat.Lens](https://github.com/sunmeat/lens) | Аналіз коду та візуалізація архітектури | [NuGet](https://www.nuget.org/packages/Sunmeat.Lens) · [Roslyn](https://www.nuget.org/packages/Sunmeat.Lens.Roslyn) · [Raster](https://www.nuget.org/packages/Sunmeat.Lens.Raster) |
| [Sunmeat.Guard](https://github.com/sunmeat/guard) | Валідація та перевірка аргументів | [NuGet](https://www.nuget.org/packages/Sunmeat.Guard) |
| [Sunmeat.Diff](https://github.com/sunmeat/diff) | Порівняння даних і патчі | [NuGet](https://www.nuget.org/packages/Sunmeat.Diff) |
| [Sunmeat.Morph](https://github.com/sunmeat/morph) | Зіставлення та перетворення об’єктів | [NuGet](https://www.nuget.org/packages/Sunmeat.Morph) |
| [Sunmeat.Forge](https://github.com/sunmeat/forge) | Синтетичні та тестові дані | [NuGet](https://www.nuget.org/packages/Sunmeat.Forge) |
| [Sunmeat.Signal](https://github.com/sunmeat/signal) | Багатоканальні сповіщення | [NuGet](https://www.nuget.org/packages/Sunmeat.Signal) · [Extensions.DependencyInjection](https://www.nuget.org/packages/Sunmeat.Signal.Extensions.DependencyInjection) |
| [Sunmeat.Vault](https://github.com/sunmeat/vault) | Криптографія та зберігання секретів | [NuGet](https://www.nuget.org/packages/Sunmeat.Vault) |
| [Sunmeat.Portal](https://github.com/sunmeat/portal) | Файлові системи, сховища та резервні копії | Не в публічному каталозі |
| [Sunmeat.Scribe](https://github.com/sunmeat/scribe) | Створення та обробка документів | У розробці |
| [Sunmeat.Flux](https://github.com/sunmeat/flux) | Внутрішньопроцесний Mediator, CQRS та Event Bus | У розробці |
| [Sunmeat.Synapse](https://github.com/sunmeat/synapse) | Єдиний API для ШІ та маршрутизація моделей | У розробці |

[Усі опубліковані пакети](https://www.nuget.org/profiles/sunmeat) · [Сайт екосистеми](https://sunmeat.dev/)

---

## ❤️ Підтримайте проєкт

Sunmeat.Pulse — безкоштовне програмне забезпечення з відкритим вихідним кодом, яке створює та підтримує незалежний розробник.

Якщо Pulse заощаджує ваш час, спрощує налагодження або стає корисною частиною ваших проєктів, ви можете підтримати його подальший розвиток.

Ваша підтримка допомагає фінансувати таку роботу.

- Нові можливості, джерела логування та формати файлів.
- Покращення продуктивності й оптимізацію.
- Красиві теми термінала та інструменти діагностики.
- Документацію, приклади й автоматизовані тести.
- Довгострокову підтримку та сумісність.
- Нові відкриті .NET-бібліотеки й інструменти для розробників.

Кожен внесок, незалежно від його розміру, має значення.

[![Підтримати розробку](https://img.shields.io/badge/Support_development-EA4AAA?style=for-the-badge&logo=githubsponsors&logoColor=white)](https://sunmeat.dev/support)
[![Patreon](https://img.shields.io/badge/Patreon-000000?style=for-the-badge&logo=patreon&logoColor=white)](https://www.patreon.com/sunmeat)
[![Monobank](https://img.shields.io/badge/Monobank-181717?style=for-the-badge&logoColor=white)](https://send.monobank.ua/2YRyvEGWAn)
[![Зірка на GitHub](https://img.shields.io/badge/Star_on_GitHub-181717?style=for-the-badge&logo=github&logoColor=white)](https://github.com/sunmeat/pulse)
[![Сайт розробника](https://img.shields.io/badge/sunmeat.dev-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)](https://sunmeat.dev/)

Ви також можете підтримати проєкт, поставивши зірочку на GitHub, повідомивши про помилки, долучившись до розробки або розповівши про Pulse іншим розробникам.


---

**Створено з допитливістю. Відкрито для спільноти.**

Copyright © 2026 Oleksandr Zahoruiko · [sunmeat.dev](https://sunmeat.dev/)
