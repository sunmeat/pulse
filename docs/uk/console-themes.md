# Теми термінала

У `PulseTheme.All` доступні Default, Minimal, Modern, Neon, Retro, Monochrome, Dracula, Nord, Solarized, Matrix, Cyberpunk, Pastel і Ocean. Власна незмінна тема `PulseConsoleTheme` приймає кольори `#RRGGBB`. Категорію, час, значки, потік помилок і перенесення рядків можна налаштувати окремо.

```csharp
Pulse.Configure(options =>
{
    options.Console.Theme = PulseTheme.Nord with { SuccessColor = "#55E5BD" };
    options.Console.Unicode = false;
    options.Console.TimestampFormat = "HH:mm:ss";
});
```

Автоматичний режим обирає 16 або 256 кольорів чи TrueColor залежно від термінала. Перенаправлення й непорожня змінна `NO_COLOR` вимикають автоматичні кольори. Явне налаштування має перевагу над автоматичним. Monochrome завжди виводить звичайний текст. У шаблонах доступні `{Time}`, `{Level}`, `{Icon}`, `{Category}` й `{Message}`.
