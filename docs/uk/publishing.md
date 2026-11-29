# Збирання й публікація пакетів NuGet

Підготовлена версія — `1.0.0`. Метадані пакета задано в `Directory.Build.targets` і файлах проєктів. Змінюйте версію лише за погодженням супровідника. Використовуйте SDK із `global.json` та встановіть чотири середовища виконання бібліотеки.

```bash
dotnet restore
dotnet format --verify-no-changes --no-restore
dotnet build -c Release
dotnet test -c Release
dotnet pack -c Release -o artifacts
bash scripts/check-readme.sh
bash scripts/check-package.sh artifacts
```

У Windows використовуйте `./scripts/check-readme.ps1` і `./scripts/check-package.ps1 artifacts`. Перевірка читає метадані, README, значок, збірки й символи Source Link. Вона встановлює бібліотеку з локального джерела та CLI в тимчасовому каталозі.

Перед першою публікацією налаштуйте NuGet Trusted Publishing для власника `sunmeat`, репозиторію `pulse`, файлу `publish.yml` і середовища GitHub `nuget`. Дозвольте створення нових пакетів для точних ідентифікаторів Pulse, які випускаєте. У змінній GitHub Actions `NUGET_USER` укажіть ім’я профілю NuGet. У **Actions → Publish NuGet → Run workflow** виберіть `main` і введіть `Sunmeat.Pulse` для підтвердження. Цей процес запускається вручну. Звичайний CI створює доступні для завантаження пакети без публікації.

Щоб відобразити посилання фінансування, увімкніть спонсорство в налаштуваннях репозиторію GitHub, якщо воно доступне. Посилання ведуть на сторінку підтримки розробника. [NuGet Trusted Publishing](https://learn.microsoft.com/en-us/nuget/nuget-org/trusted-publishing) · [Вимоги до README NuGet](https://learn.microsoft.com/en-us/nuget/nuget-org/package-readme-on-nuget-org)
