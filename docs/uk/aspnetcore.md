# ASP.NET Core і Microsoft.Extensions.Logging

Установіть `Sunmeat.Pulse.Extensions.Logging` для стандартного провайдера. Установіть `Sunmeat.Pulse.AspNetCore` для логування завершення запитів. `AddPulse` реєструє провайдер для `ILogger`, `ILogger<T>`, Generic Host і генератора коду логування. Стандартний Information відповідає Info. Області та ідентифікатори подій зберігаються.

```csharp
using Sunmeat.Pulse;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
builder.Logging.AddPulse(options => options.WriteTo.File("logs/web.jsonl"));
var app = builder.Build();
app.UseRouting();
app.UsePulseRequestLogging();
app.MapGet("/orders/{id:int}", (int id) => id);
await app.RunAsync();
```

Проміжний компонент записує метод, шаблон маршруту, статус, тривалість, ідентифікатор запиту й трасування. Повна URL-адреса, параметри запиту, тіло, cookies і заголовки авторизації виключені. Інші провайдери та код застосунку мають власні правила, тому приклад фільтрує звичайні діагностичні події ASP.NET Core. `Services.FlushPulseAsync()` дозволяє явно скинути дані поза життєвим циклом хоста.
