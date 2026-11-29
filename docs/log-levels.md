# Log levels and filtering

Severity increases from Trace, Debug, Info, and Success through Warning, Error, and Critical. None disables a threshold. Success is a distinct Pulse event. Its counterpart in the standard .NET level set is Information.

`Pulse.MinimumLevel` changes the global fallback threshold. A category setting wins within its exact name or dotted descendants. The nearest matching ancestor wins. The destination's minimum is applied independently. Event predicates run after redaction and can only further restrict delivery.

```csharp
Pulse.Configure(options =>
{
    options.MinimumLevel = PulseLevel.Warning;
    options.ForCategory("Inventory.Database", PulseLevel.Debug);
    options.WriteTo.Console(console => console.MinimumLevel = PulseLevel.Info);
});
```

Guard expensive argument construction with `IsEnabled`. C# still evaluates arguments before a disabled method call.
