#if DOMAIN_ONLY
using System.Collections;
namespace SQLite;

// Test-only in-memory table double. This is NOT evidence of native SQLite behavior.
[AttributeUsage(AttributeTargets.Class)] public sealed class TableAttribute(string name) : Attribute { public string Name { get; } = name; }
[AttributeUsage(AttributeTargets.Property)] public sealed class IndexedAttribute : Attribute;
[AttributeUsage(AttributeTargets.Property)] public sealed class PrimaryKeyAttribute : Attribute;
[AttributeUsage(AttributeTargets.Property)] public sealed class AutoIncrementAttribute : Attribute;
[Flags] public enum SQLiteOpenFlags { ReadWrite = 1, Create = 2, SharedCache = 4 }

public sealed class SQLiteAsyncConnection
{
    private static readonly Dictionary<string, Dictionary<Type, List<object>>> Databases = [];
    private readonly Dictionary<Type, List<object>> _tables;
    public SQLiteAsyncConnection(string path, SQLiteOpenFlags flags)
    {
        if (!Databases.TryGetValue(path, out var tables)) Databases[path] = tables = [];
        _tables = tables;
    }
    private List<object> Rows<T>()
    {
        if (!_tables.TryGetValue(typeof(T), out var rows)) _tables[typeof(T)] = rows = [];
        return rows;
    }
    public Task<int> CreateTableAsync<T>() { Rows<T>(); return Task.FromResult(0); }
    public AsyncTableQuery<T> Table<T>() => new(Rows<T>());
    public Task<T> ExecuteScalarAsync<T>(string sql, params object[] args) => Task.FromResult((T)(object)1);
    public Task<int> ExecuteAsync(string sql, params object[] args) => Task.FromResult(0);
    public Task RunInTransactionAsync(Action<SQLiteConnection> action)
    {
        action(new SQLiteConnection(_tables));
        return Task.CompletedTask;
    }
}
public sealed class AsyncTableQuery<T>(List<object> rows)
{
    public Task<int> CountAsync() => Task.FromResult(rows.Count);
    public Task<List<T>> ToListAsync() => Task.FromResult(rows.Cast<T>().ToList());
}
public sealed class SQLiteConnection(Dictionary<Type, List<object>> tables)
{
    public int DeleteAll<T>() { tables[typeof(T)] = []; return 0; }
    public int Insert(object row)
    {
        if (!tables.TryGetValue(row.GetType(), out var rows)) tables[row.GetType()] = rows = [];
        rows.Add(row);
        return 1;
    }
    public int InsertAll(IEnumerable rows)
    {
        var count = 0;
        foreach (var row in rows) count += Insert(row!);
        return count;
    }
}
#endif
