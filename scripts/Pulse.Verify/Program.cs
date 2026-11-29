using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

var root = Path.GetFullPath(args.Length > 1 ? args[1] : ".");
var mode = args.Length > 0 ? args[0] : "";
var version = XDocument.Load(Path.Combine(root, "Directory.Build.targets")).Descendants("Version").Single().Value;
if (mode == "readme")
{
    CheckReadmes(root, version);
}
else if (mode == "package" && args.Length > 2)
{
    var artifacts = Path.GetFullPath(args[2]);
    CheckPackages(root, artifacts, version);
    await Smoke(artifacts, version);
}
else
{
    Console.Error.WriteLine("Run Pulse.Verify readme <repository> or package <repository> <artifacts>.");
    return 2;
}
return 0;

static void CheckReadmes(string root, string version)
{
    const string repository = "https://github.com/sunmeat/pulse";
    const string blob = repository + "/blob/main/";
    const string raw = "https://raw.githubusercontent.com/sunmeat/pulse/main/";
    var files = new[] { "README.md", "README.uk.md" };
    var codeBlocks = new List<string[]>();
    var counts = new List<int>();
    foreach (var file in files)
    {
        var text = File.ReadAllText(Path.Combine(root, file)).Replace("\r\n", "\n", StringComparison.Ordinal);
        var fenced = Regex.Matches(text, @"(?ms)^```[^\n]*\n.*?^```[^\n]*$");
        codeBlocks.Add(fenced.Select(block => block.Value).ToArray());
        var markdown = Regex.Replace(text, @"(?ms)^```[^\n]*\n.*?^```[^\n]*$", "");
        Need(!Regex.IsMatch(markdown, "<(?:/?[A-Za-z][A-Za-z0-9-]*\\b|!|\\?)"), $"{file} contains raw HTML.");
        Need(Regex.IsMatch(markdown, @"\A!\[[^\]]+\]\(" + Regex.Escape(raw + "docs/pulse.png") + @"\)\n\n# Sunmeat\.Pulse\n"),
            $"{file} must start with its Markdown logo and title.");
        Need(text.Contains("**" + version + "**", StringComparison.Ordinal), $"{file} is missing the package version.");
        Need(fenced.Any(block => block.Value.Contains("dotnet add package Sunmeat.Pulse --version " + version, StringComparison.Ordinal)),
            $"{file} is missing the versioned install example.");
        foreach (Match match in Regex.Matches(markdown, @"(!?)\[[^\]\n]*\]\(([^)\n]+)\)"))
        {
            var target = match.Groups[2].Value;
            Need(Uri.TryCreate(target, UriKind.Absolute, out var uri) && uri.Scheme == "https", $"{file} has a non-HTTPS link.");
            if (match.Groups[1].Length != 0)
                Need(uri!.Host is "raw.githubusercontent.com" or "img.shields.io" or "github.com", $"{file} has an unsupported image host.");
            var prefix = target.StartsWith(blob, StringComparison.Ordinal) ? blob :
                target.StartsWith(raw, StringComparison.Ordinal) ? raw : null;
            if (prefix is not null)
            {
                var relative = Uri.UnescapeDataString(target[prefix.Length..].Split('#', '?')[0]);
                Need(File.Exists(Path.Combine(root, relative)), $"{file} links to missing {relative}.");
            }
        }
        Need(markdown.Contains(blob + files.Single(other => other != file), StringComparison.Ordinal), $"{file} is missing its language switch.");
        Need(Regex.Matches(markdown, @"Support_development[^\n]*\]\(https://sunmeat\.dev/support\)").Count == 2,
            $"{file} must contain two support buttons linked to sunmeat.dev/support.");
        counts.Add(Regex.Matches(markdown, "(?m)^## ").Count);
        Console.WriteLine($"{file}: links, logos, support badges, version and Markdown checks passed.");
    }
    Need(codeBlocks[0].SequenceEqual(codeBlocks[1]) && counts[0] == counts[1], "The README versions have different examples or sections.");
    Need(File.ReadAllLines(Path.Combine(root, "CHANGELOG.md")).Any(line => line.StartsWith("## " + version, StringComparison.Ordinal)),
        "CHANGELOG.md is missing the current version.");
    var metadata = XDocument.Load(Path.Combine(root, "Directory.Build.targets"));
    var project = XDocument.Load(Path.Combine(root, "src", "Sunmeat.Pulse", "Sunmeat.Pulse.csproj"));
    Need(project.Descendants("PackageId").Single().Value == "Sunmeat.Pulse" &&
        metadata.Descendants("PackageIcon").Single().Value == "pulse.png" &&
        metadata.Descendants("PackageReadmeFile").Single().Value == "README.md", "NuGet package metadata is incomplete.");
    Need(File.ReadAllText(Path.Combine(root, ".github", "FUNDING.yml")).Contains("https://sunmeat.dev/support", StringComparison.Ordinal),
        "GitHub funding configuration is missing.");
}

static void CheckPackages(string root, string artifacts, string version)
{
    var ids = Directory.GetFiles(Path.Combine(root, "src"), "*.csproj", SearchOption.AllDirectories)
        .Select(project => XDocument.Load(project).Descendants("PackageId").Single().Value).Order().ToArray();
    Need(Directory.GetFiles(artifacts, "*.nupkg").Length == ids.Length, "Unexpected number of NuGet packages.");
    foreach (var id in ids)
    {
        var package = Path.Combine(artifacts, $"{id}.{version}.nupkg");
        using var archive = ZipFile.OpenRead(package);
        foreach (var name in new[] { "README.md", "README.uk.md", "pulse.png" })
        {
            using var entry = Required(archive, name).Open();
            using var actual = new MemoryStream();
            entry.CopyTo(actual);
            var expected = File.ReadAllBytes(name.EndsWith(".png", StringComparison.Ordinal)
                ? Path.Combine(root, "docs", name) : Path.Combine(root, name));
            Need(actual.ToArray().SequenceEqual(expected), $"{id} contains an incorrect {name}.");
            if (name.EndsWith(".png", StringComparison.Ordinal))
            {
                Need(expected.Length > 24 && expected[16..24].SequenceEqual(new byte[] { 0, 0, 0, 128, 0, 0, 0, 128 }),
                    "The package icon must be 128 × 128 pixels.");
            }
        }
        using var metadataStream = Required(archive, id + ".nuspec").Open();
        var nuget = XDocument.Load(metadataStream);
        XNamespace ns = nuget.Root!.Name.Namespace;
        var metadata = nuget.Root!.Element(ns + "metadata")!;
        foreach (var (key, value) in new[] { ("id", id), ("version", version), ("authors", "Олександр Загоруйко"),
                     ("license", "MIT"), ("icon", "pulse.png"), ("readme", "README.md"),
                     ("copyright", "Copyright © 2026 Oleksandr Zahoruiko (sunmeat.dev)") })
            Need(metadata.Element(ns + key)?.Value == value, $"{id} has invalid {key} metadata.");
        var repository = metadata.Element(ns + "repository");
        Need(repository?.Attribute("url")?.Value == "https://github.com/sunmeat/pulse", $"{id} is missing repository metadata.");
        var commit = repository?.Attribute("commit")?.Value ?? "";
        Need(Regex.IsMatch(commit, "^[0-9a-f]{40}$"), $"{id} is missing its Source Link commit.");

        if (id.EndsWith(".Cli", StringComparison.Ordinal))
        {
            Required(archive, "tools/net10.0/any/DotnetToolSettings.xml");
            Required(archive, "tools/net10.0/any/" + id + ".dll");
            using var symbols = ZipFile.OpenRead(Path.Combine(artifacts, $"{id}.{version}.snupkg"));
            CheckSourceLink(symbols, "tools/net10.0/any/" + id + ".pdb", commit);
        }
        else
        {
            var dependencyGroups = metadata.Element(ns + "dependencies")?.Elements(ns + "group")
                .Select(group => group.Attribute("targetFramework")?.Value ?? "").ToHashSet() ?? [];
            using var symbols = ZipFile.OpenRead(Path.Combine(artifacts, $"{id}.{version}.snupkg"));
            foreach (var tfm in new[] { "net8.0", "net9.0", "net10.0", "net11.0" })
            {
                Required(archive, $"lib/{tfm}/{id}.dll");
                Required(archive, $"lib/{tfm}/{id}.xml");
                Need(dependencyGroups.Contains(tfm), $"{id} is missing a dependency group for {tfm}.");
                CheckSourceLink(symbols, $"lib/{tfm}/{id}.pdb", commit);
            }
        }
        Console.WriteLine($"{id} {version}: content, metadata and supported targets verified.");
    }
}

static void CheckSourceLink(ZipArchive symbols, string path, string commit)
{
    using var pdb = Required(symbols, path).Open();
    using var bytes = new MemoryStream();
    pdb.CopyTo(bytes);
    Need(Encoding.UTF8.GetString(bytes.ToArray()).Contains("raw.githubusercontent.com/sunmeat/pulse/" + commit, StringComparison.Ordinal),
        $"{path} is missing Source Link.");
}

static async Task Smoke(string feed, string version)
{
    var directory = Directory.CreateTempSubdirectory("pulse-package-").FullName;
    try
    {
        var escapedFeed = System.Security.SecurityElement.Escape(feed);
        await File.WriteAllTextAsync(Path.Combine(directory, "NuGet.Config"), $"""
            <configuration>
              <packageSources>
                <clear />
                <add key="local" value="{escapedFeed}" />
                <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
              </packageSources>
              <packageSourceMapping>
                <packageSource key="local"><package pattern="Sunmeat.Pulse" /><package pattern="Sunmeat.Pulse.*" /></packageSource>
                <packageSource key="nuget.org"><package pattern="*" /></packageSource>
              </packageSourceMapping>
            </configuration>
            """);
        await File.WriteAllTextAsync(Path.Combine(directory, "Smoke.csproj"), $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFrameworks>net8.0;net9.0;net10.0;net11.0</TargetFrameworks>
                <CheckEolTargetFramework>false</CheckEolTargetFramework>
                <OutputType>Exe</OutputType>
                <ImplicitUsings>enable</ImplicitUsings>
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="Sunmeat.Pulse" Version="[{version}]" />
              </ItemGroup>
            </Project>
            """);
        await File.WriteAllTextAsync(Path.Combine(directory, "Program.cs"), """
            using System.Reflection;
            using Sunmeat.Pulse;
            if (typeof(Pulse).Assembly.GetCustomAttribute<AssemblyCompanyAttribute>()?.Company != "sunmeat.dev")
                throw new InvalidOperationException("Invalid assembly company.");
            Pulse.Success("Hello from Sunmeat.Pulse!");
            """);
        await Run(directory, "restore", "Smoke.csproj", "--configfile", "NuGet.Config");
        await Run(directory, "build", "Smoke.csproj", "-c", "Release", "--no-restore");
        foreach (var tfm in new[] { "net8.0", "net9.0", "net10.0", "net11.0" })
            await Run(directory, "run", "--project", "Smoke.csproj", "-c", "Release", "--no-build", "-f", tfm);

        await Run(directory, "tool", "install", "Sunmeat.Pulse.Cli", "--version", version, "--tool-path", "tools", "--configfile", "NuGet.Config");
        var executable = Path.Combine(directory, "tools", OperatingSystem.IsWindows() ? "pulse.exe" : "pulse");
        using var tool = Process.Start(new ProcessStartInfo(executable, "themes") { WorkingDirectory = directory })!;
        await tool.WaitForExitAsync();
        Need(tool.ExitCode == 0, "The installed Pulse CLI could not list themes.");
    }
    finally
    {
        Directory.Delete(directory, recursive: true);
    }
}

static async Task Run(string directory, params string[] arguments)
{
    var start = new ProcessStartInfo("dotnet") { WorkingDirectory = directory };
    start.Environment["NUGET_PACKAGES"] = Path.Combine(directory, "packages");
    foreach (var argument in arguments)
        start.ArgumentList.Add(argument);
    using var process = Process.Start(start)!;
    await process.WaitForExitAsync();
    Need(process.ExitCode == 0, $"dotnet {arguments[0]} failed during local package installation.");
}

static ZipArchiveEntry Required(ZipArchive archive, string path) =>
    archive.GetEntry(path) ?? throw new InvalidDataException($"Missing package entry {path}.");

static void Need(bool condition, string message)
{
    if (!condition)
        throw new InvalidDataException(message);
}
