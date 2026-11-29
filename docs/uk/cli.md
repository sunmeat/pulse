# Командний інструмент Pulse

Після публікації виконайте `dotnet tool install --global Sunmeat.Pulse.Cli --version 1.0.0` на машині із середовищем .NET 10. Інструмент читає локальні файли. Використовуйте JSONL для структурованого перегляду й експорту.

```shell
pulse view logs/app.jsonl
pulse search logs/app.jsonl "timeout"
pulse stats logs/app.jsonl
pulse tail logs/app.log --follow
pulse export logs/app.jsonl --format html
pulse convert logs/app.jsonl logs/app.csv
pulse themes
pulse demo
```

Tail стежить за відкритим файлом. Після ротації відкрийте новий сегмент. Для інтерактивних фільтрів, огляду винятків і вибіркового експорту відкрийте самодостатній звіт HTML.
