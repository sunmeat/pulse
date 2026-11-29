# Terminal themes

Browse `PulseTheme.All` for Default, Minimal, Modern, Neon, Retro, Monochrome, Dracula, Nord, Solarized, Matrix, Cyberpunk, Pastel, and Ocean. Configure an immutable `PulseConsoleTheme` with `#RRGGBB` colors. Category, timestamp, icon, error stream, and wrapping can be set independently.

```csharp
Pulse.Configure(options =>
{
    options.Console.Theme = PulseTheme.Nord with { SuccessColor = "#55E5BD" };
    options.Console.Unicode = false;
    options.Console.TimestampFormat = "HH:mm:ss";
});
```

Auto color uses 16 colors, 256 colors, or TrueColor based on terminal capabilities. Redirection and a nonempty `NO_COLOR` disable auto color. An explicit color mode overrides detection. Monochrome always stays plain. A custom template recognizes `{Time}`, `{Level}`, `{Icon}`, `{Category}`, and `{Message}`.
