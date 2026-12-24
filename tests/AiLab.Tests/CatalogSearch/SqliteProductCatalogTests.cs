using CatalogSearch.Catalog;
using Microsoft.Data.Sqlite;

namespace AiLab.Tests.CatalogSearch;

/// <summary>A folder with a database file that is deleted at the end of the test.</summary>
public sealed class TempDatabase : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"ailab-{Guid.NewGuid():N}");

    public string DbPath => Path.Combine(_folder, "nested", "catalog.db");

    public void Dispose()
    {
        // Pooled connections keep the file open, and Windows does not delete open files.
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }
}

public sealed class SqliteProductCatalogTests : ProductCatalogTests, IDisposable
{
    private readonly TempDatabase _database;

    public SqliteProductCatalogTests() : this(new TempDatabase())
    {
    }

    private SqliteProductCatalogTests(TempDatabase database)
        : base(products => SqliteProductCatalog.OpenOrCreate(database.DbPath, () => products, out _)) =>
        _database = database;

    public void Dispose() => _database.Dispose();
}

public sealed class SqliteCatalogFileTests : IDisposable
{
    private readonly TempDatabase _database = new();

    private static IReadOnlyList<Product> LoadCatalog() =>
        CatalogFile.Load(Path.Combine(AppContext.BaseDirectory, "catalog.json"));

    public void Dispose() => _database.Dispose();

    [Fact]
    public void OpenOrCreate_ExistingFile_KeepsItsDataAndDoesNotReadTheSource()
    {
        SqliteProductCatalog.OpenOrCreate(_database.DbPath, LoadCatalog, out var createdFirst);

        var reopened = SqliteProductCatalog.OpenOrCreate(
            _database.DbPath, () => throw new InvalidOperationException("must not load"), out var createdAgain);

        Assert.True(createdFirst);
        Assert.False(createdAgain);
        Assert.Equal(200, reopened.Search(new SearchCriteria()).TotalMatches);
    }

    [Fact]
    public void OpenOrCreate_LoadFails_NextStartCreatesTheCatalog()
    {
        Assert.Throws<IOException>(() => SqliteProductCatalog.OpenOrCreate(
            _database.DbPath, () => throw new IOException("broken"), out _));

        var catalog = SqliteProductCatalog.OpenOrCreate(_database.DbPath, LoadCatalog, out var created);

        Assert.True(created);
        Assert.Equal(200, catalog.Search(new SearchCriteria()).TotalMatches);
    }

    [Fact]
    public void OpenOrCreate_OtherSchemaVersion_AsksToDeleteTheFile()
    {
        SqliteProductCatalog.OpenOrCreate(_database.DbPath, LoadCatalog, out _);
        using (var connection = new SqliteConnection($"Data Source={_database.DbPath}"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA user_version = 99";
            command.ExecuteNonQuery();
        }

        var ex = Assert.Throws<InvalidOperationException>(
            () => SqliteProductCatalog.OpenOrCreate(_database.DbPath, LoadCatalog, out _));

        Assert.Contains("Delete the file", ex.Message);
    }

    [Fact]
    public void FullCatalog_BothProvidersReturnTheSame()
    {
        var products = LoadCatalog();
        var memory = new InMemoryProductCatalog(products);
        var sqlite = SqliteProductCatalog.OpenOrCreate(_database.DbPath, () => products, out _);

        Assert.Equal(memory.Categories, sqlite.Categories);
        Assert.Equal(memory.Colors, sqlite.Colors);

        var criteria =
            from category in memory.Categories.Append(null)
            from color in new[] { null, "blue" }
            from size in new[] { null, "M", "42", "one-size" }
            from inStock in new[] { false, true }
            from text in new[] { null, "rain", "trail waterproof" }
            select new SearchCriteria
            {
                Category = category, Color = color, Size = size, InStockOnly = inStock, Text = text,
                MaxPrice = 120m, Limit = SearchCriteria.MaxLimit,
            };

        Assert.All(criteria, c => Assert.Equivalent(memory.Search(c), sqlite.Search(c), strict: true));
        // Equivalent ignores the order of the list, so compare it separately.
        Assert.All(criteria, c => Assert.Equal(
            memory.Search(c).Products.Select(p => p.Id), sqlite.Search(c).Products.Select(p => p.Id)));
    }
}
