using CatalogSearch.Configuration;
using Microsoft.Extensions.Configuration;

namespace AiLab.Tests.CatalogSearch;

public sealed class DotEnvFileTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("ailab-env-");

    public void Dispose() => _root.Delete(recursive: true);

    [Fact]
    public void Parse_ReadsValuesAndSkipsCommentsAndEmptyOnes()
    {
        var values = DotEnvFile.Parse(
            ["# KEY=comment", "", "EMPTY=", "not a pair", "PLAIN = a=b ", "QUOTED=\"with spaces\"", "Catalog__Provider=Sqlite"]);

        Assert.Equal(
            new Dictionary<string, string?> { ["PLAIN"] = "a=b", ["QUOTED"] = "with spaces", ["Catalog:Provider"] = "Sqlite" },
            values);
    }

    [Theory]
    [InlineData(".git")]
    [InlineData("App.slnx")]
    public void Find_LooksInParentFoldersUpToTheRepositoryRoot(string rootMarker)
    {
        var repository = _root.CreateSubdirectory("repo");
        File.WriteAllText(Path.Combine(repository.FullName, rootMarker), "");
        var project = repository.CreateSubdirectory("src/App");
        File.WriteAllText(Path.Combine(_root.FullName, ".env"), "OUTSIDE=1");

        Assert.Null(DotEnvFile.Find(project.FullName));

        var expected = Path.Combine(repository.FullName, ".env");
        File.WriteAllText(expected, "INSIDE=1");
        Assert.Equal(expected, DotEnvFile.Find(project.FullName));
    }

    [Fact]
    public void AddDotEnvFile_WinsOverSettingsButNotOverEnvironmentVariables()
    {
        var name = $"AILAB_{Guid.NewGuid():N}";
        File.WriteAllText(Path.Combine(_root.FullName, ".env"), $"{name}=file\nOnlyInFile=file");
        Environment.SetEnvironmentVariable(name, "environment");
        try
        {
            var configuration = new ConfigurationManager();
            configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["OnlyInFile"] = "settings" });
            configuration.AddEnvironmentVariables();

            configuration.AddDotEnvFile(_root.FullName);

            Assert.Equal("environment", configuration[name]);
            Assert.Equal("file", configuration["OnlyInFile"]);
        }
        finally
        {
            Environment.SetEnvironmentVariable(name, null);
        }
    }
}
