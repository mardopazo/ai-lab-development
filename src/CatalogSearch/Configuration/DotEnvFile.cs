using Microsoft.Extensions.Configuration.EnvironmentVariables;
using Microsoft.Extensions.Configuration.Memory;

namespace CatalogSearch.Configuration;

/// <summary>
/// Reads settings from the git-ignored ".env" file at the repository root. The values go only to this app's
/// configuration, not to the process environment, and real environment variables win over them.
/// </summary>
public static class DotEnvFile
{
    public static void AddDotEnvFile(this ConfigurationManager configuration, string startFolder)
    {
        if (Find(startFolder) is not { } path)
        {
            return;
        }

        var source = new MemoryConfigurationSource { InitialData = Parse(File.ReadLines(path)) };

        // Later sources win, so it goes right before the environment variables.
        var sources = ((IConfigurationBuilder)configuration).Sources;
        var environment = sources.ToList().FindLastIndex(
            s => s is EnvironmentVariablesConfigurationSource { Prefix: null or "" });
        sources.Insert(environment < 0 ? sources.Count : environment, source);
    }

    /// <summary>Looks in the folder and its parents, without leaving the repository.</summary>
    public static string? Find(string startFolder)
    {
        for (var folder = new DirectoryInfo(startFolder); folder is not null; folder = folder.Parent)
        {
            var path = Path.Combine(folder.FullName, ".env");
            if (File.Exists(path))
            {
                return path;
            }

            // The solution file marks the root in a copy without git. ".git" is a file in a git worktree.
            if (Path.Exists(Path.Combine(folder.FullName, ".git")) || folder.EnumerateFiles("*.slnx").Any())
            {
                return null;
            }
        }

        return null;
    }

    /// <summary>Reads KEY=value lines. Comments and empty values, as in .env.example, are skipped.</summary>
    public static Dictionary<string, string?> Parse(IEnumerable<string> lines)
    {
        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines.Select(l => l.Trim()))
        {
            var separator = line.IndexOf('=');
            if (line.StartsWith('#') || separator <= 0)
            {
                continue;
            }

            var value = line[(separator + 1)..].Trim();
            if (value.Length >= 2 && (value[0] is '"' or '\'') && value[^1] == value[0])
            {
                value = value[1..^1];
            }

            if (value.Length > 0)
            {
                // Same rule as environment variables: "Catalog__Provider" is "Catalog:Provider".
                values[line[..separator].Trim().Replace("__", ":")] = value;
            }
        }

        return values;
    }
}
