using System.Text;
using Microsoft.Data.Sqlite;

namespace CatalogSearch.Catalog;

/// <summary>Catalog stored in a SQLite file and filtered with SQL.</summary>
public sealed class SqliteProductCatalog : IProductCatalog
{
    // Stored in the file's user_version. 0 means the file is new and has no tables.
    private const long SchemaVersion = 1;

    private const string Schema =
        """
        CREATE TABLE products (
            id          TEXT    NOT NULL PRIMARY KEY COLLATE NOCASE,
            name        TEXT    NOT NULL,
            category    TEXT    NOT NULL COLLATE NOCASE,
            color       TEXT    NOT NULL COLLATE NOCASE,
            price_cents INTEGER NOT NULL,
            waterproof  INTEGER NOT NULL,
            description TEXT    NOT NULL,
            search_text TEXT    NOT NULL
        );
        CREATE TABLE product_stock (
            product_id TEXT    NOT NULL COLLATE NOCASE REFERENCES products (id),
            position   INTEGER NOT NULL,
            size       TEXT    NOT NULL COLLATE NOCASE,
            quantity   INTEGER NOT NULL,
            PRIMARY KEY (product_id, size)
        );
        """;

    private readonly string _connectionString;

    private SqliteProductCatalog(string connectionString)
    {
        _connectionString = connectionString;
        using var connection = Open(connectionString);
        Categories = ReadColumn(connection, "SELECT DISTINCT category FROM products ORDER BY category COLLATE BINARY");
        Colors = ReadColumn(connection, "SELECT DISTINCT color FROM products ORDER BY color COLLATE BINARY");
    }

    public IReadOnlyList<string> Categories { get; }

    public IReadOnlyList<string> Colors { get; }

    /// <summary>
    /// Opens the database, creating and filling it first when the file does not exist.
    /// An existing database is used as it is: <paramref name="loadProducts"/> is not called.
    /// </summary>
    public static SqliteProductCatalog OpenOrCreate(
        string path, Func<IReadOnlyList<Product>> loadProducts, out bool created)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var connectionString = new SqliteConnectionStringBuilder { DataSource = path }.ToString();

        using (var connection = Open(connectionString))
        {
            created = CreateIfNew(connection, path, loadProducts);
        }

        return new SqliteProductCatalog(connectionString);
    }

    public SearchResult Search(SearchCriteria criteria)
    {
        CriteriaValidator.Validate(criteria, Categories, Colors);

        using var connection = Open(_connectionString);
        using var command = connection.CreateCommand();
        // The limit applies to products, so it goes before the join that adds one row per size.
        command.CommandText =
            $"""
            WITH page AS (
                SELECT p.*, COUNT(*) OVER () AS total_matches
                FROM products p
                WHERE {BuildFilter(criteria, command.Parameters)}
                ORDER BY p.price_cents, p.id COLLATE BINARY
                LIMIT $limit
            )
            SELECT page.id, name, category, color, price_cents, waterproof, description, total_matches, size, quantity
            FROM page
            JOIN product_stock s ON s.product_id = page.id
            ORDER BY price_cents, page.id COLLATE BINARY, position
            """;
        command.Parameters.AddWithValue("$limit", criteria.Limit);
        return ReadProducts(command);
    }

    // Expects one row per size, with the sizes of a product together.
    private static SearchResult ReadProducts(SqliteCommand command)
    {
        var total = 0;
        var products = new List<Product>();
        var stock = new List<SizeStock>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var id = reader.GetString(0);
            if (products.Count == 0 || products[^1].Id != id)
            {
                total = reader.GetInt32(7);
                stock = [];
                products.Add(new Product(
                    id, reader.GetString(1), reader.GetString(2), reader.GetString(3),
                    reader.GetInt64(4) / 100m, reader.GetBoolean(5), reader.GetString(6), stock));
            }

            stock.Add(new SizeStock(reader.GetString(8), reader.GetInt32(9)));
        }

        return new SearchResult(total, products);
    }

    public Product? Find(string productId)
    {
        using var connection = Open(_connectionString);
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT p.id, name, category, color, price_cents, waterproof, description, 1, size, quantity
            FROM products p
            JOIN product_stock s ON s.product_id = p.id
            WHERE p.id = $id
            ORDER BY position
            """;
        command.Parameters.AddWithValue("$id", productId);
        return ReadProducts(command).Products.SingleOrDefault();
    }

    public StockCheck CheckStock(string productId, string size)
    {
        using var connection = Open(_connectionString);
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT p.id, s.size, s.quantity
            FROM products p
            LEFT JOIN product_stock s ON s.product_id = p.id AND s.size = $size
            WHERE p.id = $id
            """;
        command.Parameters.AddWithValue("$id", productId);
        command.Parameters.AddWithValue("$size", size.Trim());

        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            return new StockCheck(productId, size, StockStatus.UnknownProduct, 0);
        }

        return reader.IsDBNull(1)
            ? new StockCheck(reader.GetString(0), size, StockStatus.UnknownSize, 0)
            : StockCheck.ForQuantity(reader.GetString(0), reader.GetString(1), reader.GetInt32(2));
    }

    // Only fixed SQL text is concatenated here. Every value from the caller goes in a parameter.
    private static string BuildFilter(SearchCriteria c, SqliteParameterCollection parameters)
    {
        var sql = new StringBuilder("1 = 1");

        if (!string.IsNullOrWhiteSpace(c.Category))
        {
            sql.Append(" AND p.category = $category");
            parameters.AddWithValue("$category", c.Category.Trim());
        }

        if (!string.IsNullOrWhiteSpace(c.Color))
        {
            sql.Append(" AND p.color = $color");
            parameters.AddWithValue("$color", c.Color.Trim());
        }

        if (c.MinPrice is { } min)
        {
            sql.Append(" AND p.price_cents >= $minPrice");
            parameters.AddWithValue("$minPrice", ToCents(min, decimal.Ceiling));
        }

        if (c.MaxPrice is { } max)
        {
            sql.Append(" AND p.price_cents <= $maxPrice");
            parameters.AddWithValue("$maxPrice", ToCents(max, decimal.Floor));
        }

        if (c.Waterproof is { } waterproof)
        {
            sql.Append(" AND p.waterproof = $waterproof");
            parameters.AddWithValue("$waterproof", waterproof);
        }

        // Size and stock are checked on the same row: units left in another size do not count.
        sql.Append(" AND EXISTS (SELECT 1 FROM product_stock s WHERE s.product_id = p.id");
        if (!string.IsNullOrWhiteSpace(c.Size))
        {
            sql.Append(" AND s.size = $size");
            parameters.AddWithValue("$size", c.Size.Trim());
        }

        if (c.InStockOnly)
        {
            sql.Append(" AND s.quantity > 0");
        }

        sql.Append(')');

        var words = SearchText.SplitWords(c.Text);
        for (var i = 0; i < words.Length; i++)
        {
            // search_text has a space before every word, so " word" only matches where a word starts.
            // instr, unlike LIKE, has no wildcards to escape.
            sql.Append($" AND instr(p.search_text, $word{i}) > 0");
            parameters.AddWithValue($"$word{i}", " " + words[i]);
        }

        return sql.ToString();
    }

    private static bool CreateIfNew(SqliteConnection connection, string path, Func<IReadOnlyList<Product>> loadProducts)
    {
        // Tables, rows and version are written in one transaction, so an interrupted
        // creation leaves an empty file that is filled on the next start.
        using var transaction = connection.BeginTransaction();
        var version = (long)Execute(connection, transaction, "PRAGMA user_version")!;
        if (version == SchemaVersion)
        {
            return false;
        }

        if (version != 0)
        {
            throw new InvalidOperationException(
                $"The database '{path}' has schema version {version}, but {SchemaVersion} is expected. Delete the file to create it again.");
        }

        Execute(connection, transaction, Schema);
        foreach (var product in loadProducts())
        {
            Insert(connection, transaction, product);
        }

        Execute(connection, transaction, $"PRAGMA user_version = {SchemaVersion}");
        transaction.Commit();
        return true;
    }

    private static void Insert(SqliteConnection connection, SqliteTransaction transaction, Product p)
    {
        Execute(connection, transaction,
            """
            INSERT INTO products (id, name, category, color, price_cents, waterproof, description, search_text)
            VALUES ($id, $name, $category, $color, $price, $waterproof, $description, $searchText)
            """,
            ("$id", p.Id), ("$name", p.Name), ("$category", p.Category), ("$color", p.Color),
            ("$price", ToCents(p.Price, decimal.Round)), ("$waterproof", p.Waterproof), ("$description", p.Description),
            ("$searchText", " " + string.Join(' ', SearchText.WordsOf(p))));

        for (var i = 0; i < p.Stock.Count; i++)
        {
            Execute(connection, transaction,
                "INSERT INTO product_stock (product_id, position, size, quantity) VALUES ($id, $position, $size, $quantity)",
                ("$id", p.Id), ("$position", i), ("$size", p.Stock[i].Size), ("$quantity", p.Stock[i].Quantity));
        }
    }

    // SQLite has no decimal type; whole cents avoid the rounding errors of REAL.
    // The cap keeps absurdly large filters from overflowing.
    private static long ToCents(decimal price, Func<decimal, decimal> round) =>
        (long)round(Math.Min(price, 1_000_000_000_000m) * 100);

    private static object? Execute(
        SqliteConnection connection, SqliteTransaction transaction, string sql, params (string Name, object Value)[] parameters)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return command.ExecuteScalar();
    }

    private static List<string> ReadColumn(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        var values = new List<string>();
        while (reader.Read())
        {
            values.Add(reader.GetString(0));
        }

        return values;
    }

    private static SqliteConnection Open(string connectionString)
    {
        var connection = new SqliteConnection(connectionString);
        connection.Open();
        return connection;
    }
}
