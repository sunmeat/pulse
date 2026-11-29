# Contributing

Use the .NET SDK specified in `global.json` and install the .NET 8, 9, 10, and 11 runtimes. Integration tests start an ASP.NET Core loopback server and a temporary SQLite database.

```bash
dotnet restore
dotnet format --verify-no-changes --no-restore
dotnet build -c Release
dotnet test -c Release
bash scripts/check-readme.sh
```

Update English and Ukrainian documentation together. Keep sample values synthetic. Include reproducible tests for changes to privacy, delivery, formats, or compatibility. Release version changes are decided by the maintainer.
