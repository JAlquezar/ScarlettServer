using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace ScarlettServer.Services.Database;

/// <summary>
/// The functions of MySQL that SQLite does not have. The dates are the ones of the clock of the server, as MySQL does, so that what a
/// script writes with os.date and what the database writes are the same hour.
/// </summary>
internal static partial class SqliteFunctions
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void Callback(IntPtr context, int count, IntPtr values);
    private delegate object? Function(object?[] a);

    // They live as long as the program: SQLite keeps their addresses.
    private static readonly List<(string Name, int Count, Callback Call)> All = Build();

    public static void Register(IntPtr db)
    {
        foreach ((string name, int count, Callback call) in All)
            _ = SqliteApi.sqlite3_create_function_v2(db, SqliteApi.Utf8(name), count, 1, IntPtr.Zero, call, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
    }

    private delegate void Adder(string names, int count, Function f);

    private static List<(string, int, Callback)> Build()
    {
        var all = new List<(string, int, Callback)>();
        void Add(string names, int count, Function f)
        {
            foreach (string name in names.Split(' ')) all.Add((name, count, (context, n, values) => Run(context, n, values, f)));
        }
        void OnDate(string name, Func<DateTime, object?> f) => Add(name, 1, a => Date(a[0]) is { } d ? f(d) : null);
        void Math1(string name, Func<double, double> f) => Add(name, 1, a => a[0] is null ? null : Fine(f(Num(a[0]))));

        Add("now sysdate", 0, _ => Write(DateTime.Now));
        Add("curdate", 0, _ => DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Add("curtime", 0, _ => DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture));
        Add("utc_timestamp", 0, _ => Write(DateTime.UtcNow));
        Add("unix_timestamp", 0, _ => DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        OnDate("unix_timestamp", d => new DateTimeOffset(d).ToUnixTimeSeconds());
        Add("from_unixtime", 1, a => a[0] is null ? null : Write(Unix(a[0])));
        Add("from_unixtime", 2, a => a[0] is null ? null : Format(Unix(a[0]), Str(a[1])));
        Add("date_format", 2, a => Date(a[0]) is { } d ? Format(d, Str(a[1])) : null);
        Add("scarlett_date_add", 3, a => Date(a[0]) is { } d && a[1] is not null ? Write(Move(d, Num(a[1]), Str(a[2])), OnlyDay(a[0]) && Str(a[2]) is not ("HOUR" or "MINUTE" or "SECOND")) : null);
        Add("timestampadd", 3, a => Date(a[2]) is { } d ? Write(Move(d, Num(a[1]), Str(a[0]))) : null);
        Add("timestampdiff", 3, a => Date(a[1]) is { } from && Date(a[2]) is { } to ? Between(from, to, Str(a[0])) : null);
        Add("datediff", 2, a => Date(a[0]) is { } x && Date(a[1]) is { } y ? (long)(x.Date - y.Date).TotalDays : null);
        Add("extract", 2, a => Date(a[1]) is { } d ? Str(a[0]) switch { "YEAR" => d.Year, "MONTH" => d.Month, "DAY" => d.Day, "HOUR" => d.Hour, "MINUTE" => d.Minute, _ => (long)d.Second } : null);
        OnDate("year", d => (long)d.Year);
        OnDate("month", d => (long)d.Month);
        OnDate("day", d => (long)d.Day);
        OnDate("dayofmonth", d => (long)d.Day);
        OnDate("dayofyear", d => (long)d.DayOfYear);
        OnDate("dayofweek", d => (long)d.DayOfWeek + 1);
        OnDate("weekday", d => ((long)d.DayOfWeek + 6) % 7);
        OnDate("hour", d => (long)d.Hour);
        OnDate("minute", d => (long)d.Minute);
        OnDate("second", d => (long)d.Second);
        OnDate("last_day", d => new DateTime(d.Year, d.Month, DateTime.DaysInMonth(d.Year, d.Month)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

        Add("if", 3, a => True(a[0]) ? a[1] : a[2]);
        Add("isnull", 1, a => a[0] is null ? 1L : 0L);
        Add("concat", -1, a => a.Contains(null) ? null : string.Concat(a.Select(Str)));
        Add("concat_ws", -1, a => a.Length == 0 || a[0] is null ? null : string.Join(Str(a[0]), a.Skip(1).Where(x => x is not null).Select(Str)));
        Add("greatest", -1, a => a.Contains(null) ? null : a.Aggregate((x, y) => Compare(x, y) >= 0 ? x : y));
        Add("least", -1, a => a.Contains(null) ? null : a.Aggregate((x, y) => Compare(x, y) <= 0 ? x : y));
        Add("field", -1, a => a.Length == 0 || a[0] is null ? 0L : Array.FindIndex(a, 1, x => Compare(x, a[0]) == 0) is > 0 and var at ? at : 0L);
        Add("elt", -1, a => a.Length > 0 && a[0] is not null && Num(a[0]) is >= 1 and var n && n < a.Length ? a[(int)n] : null);
        Add("left", 2, a => a[0] is null ? null : Str(a[0])[..Math.Clamp((int)Num(a[1]), 0, Str(a[0]).Length)]);
        Add("right", 2, a => a[0] is null ? null : Str(a[0])[^Math.Clamp((int)Num(a[1]), 0, Str(a[0]).Length)..]);
        Add("char_length character_length", 1, a => a[0] is null ? null : (long)Str(a[0]).Length);
        Add("lcase", 1, a => a[0] is null ? null : Str(a[0]).ToLowerInvariant());
        Add("ucase", 1, a => a[0] is null ? null : Str(a[0]).ToUpperInvariant());
        Add("reverse", 1, a => a[0] is null ? null : new string(Str(a[0]).Reverse().ToArray()));
        Add("repeat", 2, a => a[0] is null ? null : string.Concat(Enumerable.Repeat(Str(a[0]), Math.Clamp((int)Num(a[1]), 0, 10_000))));
        Add("space", 1, a => new string(' ', Math.Clamp((int)Num(a[0]), 0, 10_000)));
        Add("lpad", 3, a => Pad(a, left: true));
        Add("rpad", 3, a => Pad(a, left: false));
        Add("locate", 2, a => a.Contains(null) ? null : Str(a[1]).IndexOf(Str(a[0]), StringComparison.OrdinalIgnoreCase) + 1L);
        Add("find_in_set", 2, a => a.Contains(null) ? null : Array.FindIndex(Str(a[1]).Split(','), x => x.Equals(Str(a[0]), StringComparison.OrdinalIgnoreCase)) + 1L);
        Add("substring_index", 3, a => a.Contains(null) ? null : Part(Str(a[0]), Str(a[1]), (int)Num(a[2])));
        Add("regexp", 2, a => a.Contains(null) ? null : Regex.IsMatch(Str(a[1]), Str(a[0]), RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(200)) ? 1L : 0L);
        Add("uuid", 0, _ => Guid.NewGuid().ToString());
        Add("md5", 1, a => a[0] is null ? null : Hex(MD5.HashData(Encoding.UTF8.GetBytes(Str(a[0])))));
        Add("sha sha1", 1, a => a[0] is null ? null : Hex(SHA1.HashData(Encoding.UTF8.GetBytes(Str(a[0])))));
        Add("sha2", 2, a => a[0] is null ? null : Hex(Num(a[1]) is 512 ? SHA512.HashData(Encoding.UTF8.GetBytes(Str(a[0]))) : SHA256.HashData(Encoding.UTF8.GetBytes(Str(a[0])))));
        Add("json_unquote", 1, a => a[0] is string { Length: > 1 } s && s[0] == '"' && s[^1] == '"' ? Json(s)?.GetValue<string>() ?? s : a[0]);
        Add("json_contains", 2, a => a.Contains(null) ? null : Has(Json(Str(a[0])), Json(Str(a[1]))) ? 1L : 0L);
        Add("json_length", 1, a => a[0] is null ? null : Json(Str(a[0])) switch { JsonArray l => l.Count, JsonObject o => o.Count, _ => 1L });
        Add("database schema", 0, _ => "scarlett");
        Add("version", 0, _ => "8.0.0-scarlett-sqlite");
        Add("rand", 0, _ => Random.Shared.NextDouble());
        Add("rand", 1, a => new Random((int)Num(a[0])).NextDouble());
        Add("truncate", 2, a => a[0] is null ? null : Math.Pow(10, Num(a[1])) is var p ? Fine(Math.Truncate(Num(a[0]) * p) / p) : null);
        Add("mod", 2, a => a.Contains(null) || Num(a[1]) == 0 ? null : Fine(Num(a[0]) % Num(a[1])));
        Add("pow power", 2, a => a.Contains(null) ? null : Fine(Math.Pow(Num(a[0]), Num(a[1]))));
        Add("atan2", 2, a => a.Contains(null) ? null : Fine(Math.Atan2(Num(a[0]), Num(a[1]))));
        Add("pi", 0, _ => Math.PI);
        More(Add, OnDate);
        Math1("floor", Math.Floor); Math1("ceil", Math.Ceiling); Math1("ceiling", Math.Ceiling); Math1("sqrt", Math.Sqrt); Math1("exp", Math.Exp); Math1("ln", Math.Log); Math1("log10", Math.Log10);
        Math1("sin", Math.Sin); Math1("cos", Math.Cos); Math1("tan", Math.Tan); Math1("asin", Math.Asin); Math1("acos", Math.Acos); Math1("atan", Math.Atan);
        Math1("radians", d => d * Math.PI / 180); Math1("degrees", r => r * 180 / Math.PI);
        return all;
    }

    private static void Run(IntPtr context, int count, IntPtr values, Function f)
    {
        try
        {
            var a = new object?[count];
            for (int i = 0; i < count; i++) a[i] = SqliteApi.ReadValue(Marshal.ReadIntPtr(values, i * IntPtr.Size));
            SqliteApi.Give(context, f(a));
        }
        // Nothing may go through SQLite as an exception: it becomes the error of the query.
        catch (Exception ex) { byte[] text = Encoding.UTF8.GetBytes(ex.Message); SqliteApi.sqlite3_result_error(context, text, text.Length); }
    }

    // ---------------------------------------------------------------- values

    private static string Str(object? v) => v switch { null => "", string s => s, byte[] b => Encoding.UTF8.GetString(b), double d => d.ToString("R", CultureInfo.InvariantCulture), _ => Convert.ToString(v, CultureInfo.InvariantCulture) ?? "" };
    private static double Num(object? v) => v switch { long l => l, double d => d, bool b => b ? 1 : 0, null => 0, _ => double.TryParse(Str(v), NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : 0 };
    private static bool True(object? v) => v is not null && Num(v) != 0;
    private static object? Fine(double d) => !double.IsFinite(d) ? null : d == Math.Floor(d) && Math.Abs(d) < 1e15 ? (long)d : d;
    private static int Compare(object? a, object? b) => a is string && b is string ? string.Compare(Str(a), Str(b), StringComparison.OrdinalIgnoreCase) : Num(a).CompareTo(Num(b));
    private static string Hex(byte[] b) => Convert.ToHexString(b).ToLowerInvariant();

    private static string? Pad(object?[] a, bool left)
    {
        if (a.Contains(null)) return null;
        string s = Str(a[0]), fill = Str(a[2]);
        int size = Math.Clamp((int)Num(a[1]), 0, 10_000);
        if (s.Length >= size || fill.Length == 0) return s[..Math.Min(size, s.Length)];
        string more = string.Concat(Enumerable.Repeat(fill, (size - s.Length) / fill.Length + 1))[..(size - s.Length)];
        return left ? more + s : s + more;
    }

    private static string Part(string s, string by, int count)
    {
        if (by.Length == 0) return "";
        string[] p = s.Split(by);
        return count >= 0 ? string.Join(by, p.Take(count)) : string.Join(by, p.Skip(Math.Max(0, p.Length + count)));
    }

    private static JsonNode? Json(string s) { try { return JsonNode.Parse(s); } catch (JsonException) { return null; } }

    private static bool Has(JsonNode? all, JsonNode? one) => all switch
    {
        JsonArray list => one is JsonArray wanted ? wanted.All(w => Has(list, w)) : list.Any(x => Has(x, one)),
        JsonObject map => one is JsonObject wanted && wanted.All(w => map.TryGetPropertyValue(w.Key, out JsonNode? v) && Has(v, w.Value)),
        _ => JsonNode.DeepEquals(all, one),
    };

    // ---------------------------------------------------------------- dates

    private static readonly string[] Shapes = ["yyyy-MM-dd HH:mm:ss.FFFFFF", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm", "yyyy-MM-dd", "yyyy-MM-ddTHH:mm:ss.FFFFFF", "yyyy-MM-ddTHH:mm:ss", "yyyy-M-d H:m:s", "yyyy-M-d"];

    /// <summary>In the clock of the server. A number is read as 20261119 or 20261119143000, as MySQL does.</summary>
    public static DateTime? Date(object? v)
    {
        if (v is null) return null;
        string s = Str(v).Trim().TrimEnd('Z');
        if (DateTime.TryParseExact(s, Shapes, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime d)) return DateTime.SpecifyKind(d, DateTimeKind.Local);
        return DateTime.TryParseExact(s, ["yyyyMMddHHmmss", "yyyyMMdd"], CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? DateTime.SpecifyKind(d, DateTimeKind.Local) : null;
    }

    private static bool OnlyDay(object? v) => Str(v).Trim().Length <= 10;
    private static DateTime Unix(object? v) => DateTimeOffset.FromUnixTimeMilliseconds((long)(Num(v) * 1000)).LocalDateTime;
    private static string Write(DateTime d, bool onlyDay = false) => d.ToString(onlyDay ? "yyyy-MM-dd" : "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    private static DateTime Move(DateTime d, double n, string unit) => unit.ToUpperInvariant() switch
    {
        "SECOND" => d.AddSeconds(n), "MINUTE" => d.AddMinutes(n), "HOUR" => d.AddHours(n), "DAY" => d.AddDays(n), "WEEK" => d.AddDays(7 * n),
        "MONTH" => d.AddMonths((int)n), "QUARTER" => d.AddMonths(3 * (int)n), "YEAR" => d.AddYears((int)n), _ => throw new SqlException($"INTERVAL ... {unit} is not known"),
    };

    private static object Between(DateTime from, DateTime to, string unit)
    {
        TimeSpan t = to - from;
        int months = (to.Year - from.Year) * 12 + to.Month - from.Month;
        if (months > 0 && from.AddMonths(months) > to) months--;
        else if (months < 0 && from.AddMonths(months) < to) months++;
        return unit.ToUpperInvariant() switch
        {
            "SECOND" => (long)t.TotalSeconds, "MINUTE" => (long)t.TotalMinutes, "HOUR" => (long)t.TotalHours, "DAY" => (long)t.TotalDays, "WEEK" => (long)(t.TotalDays / 7),
            "MONTH" => (long)months, "QUARTER" => (long)(months / 3), "YEAR" => (long)(months / 12), _ => throw new SqlException($"TIMESTAMPDIFF: {unit} is not known"),
        };
    }

    private static string Format(DateTime d, string format)
    {
        var o = new StringBuilder();
        string N(string f) => d.ToString(f, CultureInfo.InvariantCulture);
        for (int i = 0; i < format.Length; i++)
        {
            if (format[i] != '%' || i + 1 == format.Length) { o.Append(format[i]); continue; }
            o.Append(format[++i] switch
            {
                'Y' => N("yyyy"), 'y' => N("yy"), 'm' => N("MM"), 'c' => d.Month.ToString(CultureInfo.InvariantCulture), 'd' => N("dd"), 'e' => d.Day.ToString(CultureInfo.InvariantCulture),
                'H' => N("HH"), 'k' => d.Hour.ToString(CultureInfo.InvariantCulture), 'h' or 'I' => N("hh"), 'i' => N("mm"), 's' or 'S' => N("ss"), 'p' => N("tt"), 'T' => N("HH:mm:ss"), 'r' => N("hh:mm:ss tt"),
                'M' => N("MMMM"), 'b' => N("MMM"), 'W' => N("dddd"), 'a' => N("ddd"), 'j' => d.DayOfYear.ToString("000", CultureInfo.InvariantCulture), 'w' => ((int)d.DayOfWeek).ToString(CultureInfo.InvariantCulture),
                'f' => N("ffffff"), var c => c.ToString(),
            });
        }
        return o.ToString();
    }
}
