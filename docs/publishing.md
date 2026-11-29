# Build and publish NuGet packages

The prepared version is `1.0.0`. The package metadata lives in `Directory.Build.targets` and each project file. Preserve the version unless the maintainer approves a change. Use the SDK in `global.json` and install the four library runtimes.

```bash
dotnet restore
dotnet format --verify-no-changes --no-restore
dotnet build -c Release
dotnet test -c Release
dotnet pack -c Release -o artifacts
bash scripts/check-readme.sh
bash scripts/check-package.sh artifacts
```

Windows equivalents are `./scripts/check-readme.ps1` and `./scripts/check-package.ps1 artifacts`. The package verifier inspects metadata, READMEs, icon, assemblies and Source Link symbols. It performs a local-feed smoke install and installs the CLI in a temporary directory.

To make the first public publication, set up NuGet Trusted Publishing for owner `sunmeat`, repository `pulse`, workflow file `publish.yml`, and GitHub environment `nuget`. Grant new package permissions for the exact Pulse package IDs being released. Set the GitHub Actions variable `NUGET_USER` to the NuGet profile name. In **Actions → Publish NuGet → Run workflow**, select `main` and enter `Sunmeat.Pulse` as confirmation. This workflow is manual. A normal CI run produces downloadable package artifacts without publishing them.

On GitHub, enable sponsorships in the repository settings to show the funding link when available. Support links point to the developer's support page. [NuGet Trusted Publishing](https://learn.microsoft.com/en-us/nuget/nuget-org/trusted-publishing) · [NuGet package README guidance](https://learn.microsoft.com/en-us/nuget/nuget-org/package-readme-on-nuget-org)
