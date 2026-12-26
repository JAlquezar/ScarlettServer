using System.Globalization;

namespace ScarlettServer.Services.Database;

/// <param name="Columns">Null for a statement that gives no rows.</param>
public sealed record SqlAnswer(string[]? Columns, List<object?[]> Rows, long Affected = 0, long InsertId = 0)
{
    public static readonly SqlAnswer Nothing = new(null, []);
}

/// <summary>What fills the holes of a query. A value is null, bool, long, double, string, byte[], a list or a map.</summary>
public sealed class SqlParameters
{
    public static readonly SqlParameters None = new();
    public IReadOnlyList<object?> List { get; init; } = [];
    public IReadOnlyDictionary<string, object?> Names { get; init; } = new Dictionary<string, object?>();
    public bool Any => List.Count > 0 || Names.Count > 0;

    /// <summary>The value of a hole. One that nobody gave is NULL, as in FiveM.</summary>
    public object? Of(SqlToken hole, ref int next)
    {
        if (hole.Raw[0] == '?') return next < List.Count ? List[next++] : ++next is var past && Names.TryGetValue(past.ToString(CultureInfo.InvariantCulture), out object? numbered) ? numbered : null;
        return Names.TryGetValue(hole.Raw, out object? value) || Names.TryGetValue(hole.Value, out value) || Names.TryGetValue("@" + hole.Value, out value) || Names.TryGetValue(":" + hole.Value, out value) ? value : null;
    }

    /// <summary>What came from a script: a list for "?", or a map for "@name".</summary>
    public static SqlParameters From(object? value) => value switch
    {
        null => None,
        IReadOnlyList<object?> list => new SqlParameters { List = list },
        IDictionary<string, object?> map => new SqlParameters { Names = map.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal) },
        _ => new SqlParameters { List = [value] },
    };
}

/// <summary>One conversation with a database. Only one thread uses it at a time.</summary>
public interface ISqlSession : IDisposable
{
    /// <summary>What to tell the owner: engine, version and place, and never a password.</summary>
    string About { get; }
    bool Alive { get; }
    SqlAnswer Run(string sql, SqlParameters parameters, bool several = false);
}
