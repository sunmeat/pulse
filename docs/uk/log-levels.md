# Рівні логування та фільтри

Важливість зростає від Trace, Debug, Info й Success до Warning, Error та Critical. None вимикає запис за відповідним порогом. Success — окремий рівень Pulse. У стандартному наборі рівнів .NET йому відповідає Information.

`Pulse.MinimumLevel` змінює глобальний поріг за замовчуванням. Поріг категорії діє для її точної назви й підкатегорій, відокремлених крапкою. Перевагу має найближча категорія. Поріг каналу виведення діє окремо. Предикати отримують подію після маскування та можуть лише звузити вибірку.

```csharp
Pulse.Configure(options =>
{
    options.MinimumLevel = PulseLevel.Warning;
    options.ForCategory("Inventory.Database", PulseLevel.Debug);
    options.WriteTo.Console(console => console.MinimumLevel = PulseLevel.Info);
});
```

Для дорогого обчислення аргументів спочатку викликайте `IsEnabled`. C# обчислює аргументи й перед вимкненим викликом.
