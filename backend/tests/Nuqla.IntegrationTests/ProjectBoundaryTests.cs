using System.Diagnostics;

public class ProjectBoundaryTests
{
    [Theory]
    [InlineData("Nuqla.Api", "../Nuqla.Infrastructure/Nuqla.Infrastructure.csproj", "Release", true)]
    [InlineData("Nuqla.Application", "../Nuqla.Domain/./Nuqla.Domain.csproj", "Release", true)]
    [InlineData("Nuqla.Infrastructure", "../Nuqla.Application/Nuqla.Application.csproj", "Release", true)]
    [InlineData("Nuqla.Domain", "../Nuqla.Application/Nuqla.Application.csproj", "Release", false)]
    [InlineData("Nuqla.Contracts", "../Nuqla.Domain/Nuqla.Domain.csproj", "Release", false)]
    [InlineData("Nuqla.Application", "../Nuqla.Infrastructure/Nuqla.Infrastructure.csproj", "Release", false)]
    [InlineData("Nuqla.Infrastructure", "../Nuqla.Api/Nuqla.Api.csproj", "Release", false)]
    [InlineData("Nuqla.Api", "../other/Nuqla.Contracts.csproj", "Release", false)]
    [InlineData("Nuqla.Application", "../Nuqla.Infrastructure/Nuqla.Infrastructure.csproj", "Debug", true)]
    public async Task BuildChecksTheEvaluatedProjectReferences(
        string layer, string reference, string configuration, bool allowed)
    {
        var root = Directory.CreateTempSubdirectory("nuqla-boundaries-");
        try
        {
            File.Copy(FindBuildRules(), Path.Combine(root.FullName, "Directory.Build.targets"));
            File.WriteAllText(Path.Combine(root.FullName, "NuGet.Config"),
                "<configuration><packageSources><clear /></packageSources></configuration>");
            var source = root.CreateSubdirectory(Path.Combine("src", layer));
            var dependency = Path.GetFullPath(reference, source.FullName);
            Directory.CreateDirectory(Path.GetDirectoryName(dependency)!);
            const string properties = "<PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>";
            File.WriteAllText(dependency, $"<Project Sdk=\"Microsoft.NET.Sdk\">{properties}</Project>");
            File.WriteAllText(Path.Combine(source.FullName, $"{layer}.csproj"),
                $"<Project Sdk=\"Microsoft.NET.Sdk\">{properties}<Import Project=\"references.props\" /></Project>");
            File.WriteAllText(Path.Combine(source.FullName, "references.props"), $"""
                <Project>
                  <ItemGroup Condition="'$(Configuration)' == 'Release'">
                    <ProjectReference Include="{reference}" />
                  </ItemGroup>
                </Project>
                """);

            var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
            {
                WorkingDirectory = source.FullName,
                ArgumentList = { "build", "--configuration", configuration, "--nologo", "--verbosity", "quiet" },
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var build = Process.Start(start) ?? throw new InvalidOperationException("Cannot start dotnet build.");
            var stdout = build.StandardOutput.ReadToEndAsync();
            var stderr = build.StandardError.ReadToEndAsync();
            try
            {
                await build.WaitForExitAsync().WaitAsync(TimeSpan.FromMinutes(2));
            }
            finally
            {
                if (!build.HasExited)
                {
                    build.Kill(entireProcessTree: true);
                    await build.WaitForExitAsync();
                }
            }
            var output = await stdout + await stderr;
            if (allowed)
                Assert.True(build.ExitCode == 0, output);
            else
            {
                Assert.NotEqual(0, build.ExitCode);
                Assert.Contains($"NUQLA001: {layer} cannot reference", output);
                Assert.Contains(Path.GetFileName(dependency), output);
            }
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private static string FindBuildRules()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Nuqla.sln")))
                return Path.Combine(dir.FullName, "Directory.Build.targets");
        throw new FileNotFoundException("Could not locate backend/Nuqla.sln from the test output.");
    }
}
