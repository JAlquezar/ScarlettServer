using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace ScarlettServer.Services.Database;

/// <summary>The functions of MySQL that fewer resources use: hours, weeks, texts and what is inside of a JSON.</summary>
internal static partial class SqliteFunctions
{
    private static void More(Adder add, Action<string, Func<DateTime, object?>> onDate)
    {
        void Any(string names, int count, Function f) => add(names, count, a => a.Contains(null) ? null : f(a));

        onDate("quarter", d => (long)(d.Month + 2) / 3);
        onDate("dayname", d => d.ToString("dddd", CultureInfo.InvariantCulture));
        onDate("monthname", d => d.ToString("MMMM", CultureInfo.InvariantCulture));
        onDate("to_days", d => d.Ticks / TimeSpan.TicksPerDay + 366);
        onDate("week", d => Week(d, 0));
        onDate("weekofyear", d => (long)ISOWeek.GetWeekOfYear(d));
        onDate("yearweek", d => YearWeek(d, 0));
        onDate("microsecond", d => d.Ticks % TimeSpan.TicksPerSecond / 10);
        Any("week", 2, a => Date(a[0]) is { } d ? Week(d, (int)Num(a[1])) : null);
        Any("yearweek", 2, a => Date(a[0]) is { } d ? YearWeek(d, (int)Num(a[1])) : null);
        Any("from_days", 1, a => Num(a[0]) is >= 366 and < 3_652_425 and var n ? Day(new DateTime((long)(n - 366) * TimeSpan.TicksPerDay)) : null);
        Any("makedate", 2, a => Num(a[0]) is >= 1 and < 9999 and var y && Num(a[1]) is >= 1 and < 1_000_000 and var n ? Day(new DateTime((int)y, 1, 1).AddDays(n - 1)) : null);
        Any("maketime", 3, a => Num(a[1]) is >= 0 and < 60 && Num(a[2]) is >= 0 and < 60 ? Hours(new TimeSpan((int)Num(a[0]), (int)Num(a[1]), (int)Num(a[2]))) : null);
        Any("time_to_sec", 1, a => Span(a[0]) is { } t ? (long)t.TotalSeconds : null);
        Any("sec_to_time", 1, a => Hours(TimeSpan.FromSeconds(Math.Clamp(Num(a[0]), -3_020_399, 3_020_399))));
        Any("timediff", 2, a => Date(a[0]) is { } x && Date(a[1]) is { } y ? Hours(x - y) : Span(a[0]) is { } p && Span(a[1]) is { } q ? Hours(p - q) : null);
        Any("addtime", 2, a => Later(a, 1));
        Any("subtime", 2, a => Later(a, -1));
        Any("time_format", 2, a => Span(a[0]) is { } t ? Format(DateTime.Today + t, Str(a[1])) : null);
        Any("str_to_date", 2, a => Read(Str(a[0]), Str(a[1])));
        Any("convert_tz", 3, a => Date(a[0]) is { } d && Zone(d, Str(a[1])) is { } from && Zone(d, Str(a[2])) is { } to ? Write(d - from + to) : null);
        add("utc_date", 0, _ => Day(DateTime.UtcNow));
        add("utc_time", 0, _ => Hours(TimeSpan.FromSeconds((long)DateTime.UtcNow.TimeOfDay.TotalSeconds)));

        Any("strcmp", 2, a => (long)Math.Sign(string.Compare(Str(a[0]), Str(a[1]), StringComparison.OrdinalIgnoreCase)));
        Any("insert", 4, a => Str(a[0]) is var s && (int)Num(a[1]) is var at && at >= 1 && at <= s.Length ? s[..(at - 1)] + Str(a[3]) + s[Math.Min(s.Length, at - 1 + ((int)Num(a[2]) is >= 0 and var n && n < s.Length ? n : s.Length))..] : a[0]);
        Any("ascii ord", 1, a => Encoding.UTF8.GetBytes(Str(a[0])) is { Length: > 0 } b ? (long)b[0] : 0L);
        Any("hex", 1, a => a[0] is long n ? n.ToString("X", CultureInfo.InvariantCulture) : Convert.ToHexString(a[0] as byte[] ?? Encoding.UTF8.GetBytes(Str(a[0]))));
        Any("unhex", 1, a => Str(a[0]) is var h && h.Length % 2 == 0 && h.All(char.IsAsciiHexDigit) ? Encoding.UTF8.GetString(Convert.FromHexString(h)) : null);
        Any("bin", 1, a => Convert.ToString((long)Num(a[0]), 2));
        Any("oct", 1, a => Convert.ToString((long)Num(a[0]), 8));
        Any("conv", 3, a => InBase(Str(a[0]).Trim().ToUpperInvariant(), (int)Num(a[1]), (int)Num(a[2])));
        Any("crc32", 1, a => Crc(Encoding.UTF8.GetBytes(Str(a[0]))));
        Any("to_base64", 1, a => Convert.ToBase64String(a[0] as byte[] ?? Encoding.UTF8.GetBytes(Str(a[0]))));
        Any("from_base64", 1, a => { byte[] b = new byte[Str(a[0]).Length]; return Convert.TryFromBase64String(Str(a[0]), b, out int n) ? Encoding.UTF8.GetString(b, 0, n) : null; });
        Any("scarlett_format", -1, a => Num(a[0]).ToString("N" + (a.Length > 1 ? Math.Clamp((int)Num(a[1]), 0, 30) : 0), CultureInfo.InvariantCulture));
        Any("locate", 3, a => (int)Num(a[2]) is >= 1 and var from && from <= Str(a[1]).Length ? Str(a[1]).IndexOf(Str(a[0]), from - 1, StringComparison.OrdinalIgnoreCase) + 1L : 0L);
        Any("regexp_like", 2, a => Pattern(a).IsMatch(Str(a[0])) ? 1L : 0L);
        Any("regexp_instr", 2, a => Pattern(a).Match(Str(a[0])) is { Success: true } m ? m.Index + 1L : 0L);
        Any("regexp_substr", 2, a => Pattern(a).Match(Str(a[0])) is { Success: true } m ? m.Value : null);
        Any("regexp_replace", 3, a => Pattern(a).Replace(Str(a[0]), Str(a[2])));
        add("any_value", 1, a => a[0]);

        Any("sign", 1, a => (long)Math.Sign(Num(a[0])));
        Any("log", 1, a => Fine(Math.Log(Num(a[0]))));
        Any("log", 2, a => Fine(Math.Log(Num(a[1])) / Math.Log(Num(a[0]))));
        Any("log2", 1, a => Fine(Math.Log2(Num(a[0]))));
        Any("cot", 1, a => Fine(1 / Math.Tan(Num(a[0]))));
        Any("bit_count", 1, a => (long)System.Numerics.BitOperations.PopCount((ulong)(long)Num(a[0])));
        Any("inet_aton", 1, a => Str(a[0]).Split('.') is { Length: 4 } p && p.All(x => byte.TryParse(x, out _)) ? p.Aggregate(0L, (n, x) => n * 256 + byte.Parse(x, CultureInfo.InvariantCulture)) : null);
        Any("inet_ntoa", 1, a => Num(a[0]) is >= 0 and <= uint.MaxValue and var n ? $"{(uint)n >> 24}.{(uint)n >> 16 & 255}.{(uint)n >> 8 & 255}.{(uint)n & 255}" : null);

        // A text that is a whole object or a whole list counts as one: SQLite does not say which texts came from another function of JSON.
        Any("json_keys", 1, a => Json(Str(a[0])) is JsonObject o ? Text(new JsonArray([.. o.Select(p => (JsonNode)p.Key)])) : null);
        Any("json_keys", 2, a => At(Json(Str(a[0])), Str(a[1])) is JsonObject o ? Text(new JsonArray([.. o.Select(p => (JsonNode)p.Key)])) : null);
        Any("json_length", 2, a => Find(Json(Str(a[0])), Str(a[1]), out JsonNode? n) ? n switch { JsonArray l => l.Count, JsonObject o => o.Count, _ => 1L } : null);
        Any("json_contains", 3, a => Find(Json(Str(a[0])), Str(a[2]), out JsonNode? n) ? Has(n, Json(Str(a[1]))) ? 1L : 0L : null);
        Any("json_contains_path", -1, a => a.Length < 3 ? null : (Str(a[1]).Equals("all", StringComparison.OrdinalIgnoreCase) ? a.Skip(2).All(p => Find(Json(Str(a[0])), Str(p), out _)) : a.Skip(2).Any(p => Find(Json(Str(a[0])), Str(p), out _))) ? 1L : 0L);
        Any("scarlett_json_type", 1, a => Json(Str(a[0])) is var n && n is null ? "NULL" : n.GetValueKind() switch
        {
            JsonValueKind.Object => "OBJECT", JsonValueKind.Array => "ARRAY", JsonValueKind.String => "STRING", JsonValueKind.True or JsonValueKind.False => "BOOLEAN",
            _ => n.ToJsonString().AsSpan().IndexOfAny(".eE") < 0 ? "INTEGER" : "DOUBLE",
        });
        Any("json_depth", 1, a => Depth(Json(Str(a[0]))));
        Any("json_pretty", 1, a => Json(Str(a[0]))?.ToJsonString(Pretty) ?? "null");
        Any("json_overlaps", 2, a => (Json(Str(a[0])), Json(Str(a[1]))) switch
        {
            (JsonObject x, JsonObject y) => x.Any(p => y.TryGetPropertyValue(p.Key, out JsonNode? v) && JsonNode.DeepEquals(v, p.Value)),
            var (x, y) => Each(x).Any(v => Each(y).Any(w => JsonNode.DeepEquals(v, w))),
        } ? 1L : 0L);
        add("json_array_append", -1, a =>
        {
            if (a.Length < 3 || a[0] is null || Json(Str(a[0])) is not { } all) return null;
            for (int i = 1; i + 1 < a.Length; i += 2)
            {
                if (!Find(all, Str(a[i]), out JsonNode? n)) continue;
                if (n is JsonArray l) { l.Add(Part(a[i + 1])); continue; }
                var two = new JsonArray(n?.DeepClone(), Part(a[i + 1]));
                if (n is null || n.Parent is null) { if (ReferenceEquals(n, all)) all = two; else continue; } else n.ReplaceWith(two);
            }
            return Text(all);
        });
        add("json_merge_preserve json_merge", -1, a => a.Length == 0 || a.Contains(null) ? null : Text(a.Select(x => Json(Str(x))).Aggregate(Merge)));
        Any("json_search", 3, a => Search(Json(Str(a[0])), "$", new Regex("^" + Regex.Escape(Str(a[2])).Replace("%", ".*").Replace("_", ".") + "$", RegexOptions.IgnoreCase | RegexOptions.Singleline, Patience)).ToList() is { Count: > 0 } found
            ? Str(a[1]).Equals("one", StringComparison.OrdinalIgnoreCase) || found.Count == 1 ? Text(found[0]) : Text(new JsonArray([.. found.Select(f => (JsonNode)f)])) : null);
    }

    private static readonly TimeSpan Patience = TimeSpan.FromMilliseconds(200);
    private static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }, Tight = new() { Encoder = Pretty.Encoder };

    private static Regex Pattern(object?[] a) => new(Str(a[1]), RegexOptions.IgnoreCase, Patience);

    private static string? InBase(string s, int from, int to)
    {
        if (from is < 2 or > 36 || to is < 2 or > 36) return null;
        ulong n = 0;
        foreach (char c in s)
        {
            int digit = char.IsAsciiDigit(c) ? c - '0' : char.IsAsciiLetterUpper(c) ? c - 'A' + 10 : 99;
            if (digit >= from) break;
            n = unchecked(n * (ulong)from + (ulong)digit);
        }
        var o = new StringBuilder();
        do { o.Insert(0, "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ"[(int)(n % (ulong)to)]); n /= (ulong)to; } while (n > 0);
        return o.ToString();
    }

    private static long Crc(byte[] data)
    {
        uint crc = ~0u;
        foreach (byte b in data) { crc ^= b; for (int i = 0; i < 8; i++) crc = (crc & 1) != 0 ? crc >> 1 ^ 0xEDB88320u : crc >> 1; }
        return ~crc;
    }

    // ---------------------------------------------------------------- hours and weeks

    private static string Day(DateTime d) => Write(d, onlyDay: true);
    private static string Hours(TimeSpan t) => $"{(t < TimeSpan.Zero ? "-" : "")}{(long)Math.Abs(t.TotalHours):00}:{Math.Abs(t.Minutes):00}:{Math.Abs(t.Seconds):00}";

    /// <summary>'-26:10:00', '2026-01-01 10:20:30' (its hour) or 102030.</summary>
    private static TimeSpan? Span(object? v)
    {
        string s = Str(v).Trim();
        if (!s.Contains(':') && Num(v) is var n && (n != 0 || s is "0")) return new TimeSpan((int)(n / 10000), (int)(n / 100 % 100), (int)(n % 100));
        if (s.Contains('-', StringComparison.Ordinal) && s.LastIndexOf('-') > 0) return Date(v)?.TimeOfDay;
        bool less = s.StartsWith('-');
        string[] p = s.TrimStart('-').Split(':');
        if (p.Length is < 2 or > 3 || !int.TryParse(p[0], out int h) || !int.TryParse(p[1], out int m) || !double.TryParse(p.Length > 2 ? p[2] : "0", NumberStyles.Float, CultureInfo.InvariantCulture, out double sec)) return null;
        TimeSpan t = new TimeSpan(h, m, 0) + TimeSpan.FromSeconds(sec);
        return less ? -t : t;
    }

    private static string? Later(object?[] a, int way) =>
        Span(a[1]) is not { } more ? null : Str(a[0]).LastIndexOf('-') > 0 ? Date(a[0]) is { } d ? Write(d + way * more) : null : Span(a[0]) is { } t ? Hours(t + way * more) : null;

    /// <summary>0: from Sunday to Saturday, and what is before the first Sunday is the week 0. 1: from Monday, and the first one has four days. 3: as the calendars of Europe.</summary>
    private static object Week(DateTime d, int mode)
    {
        if (mode == 3) return (long)ISOWeek.GetWeekOfYear(d);
        if ((mode & 1) == 0) return (long)(d.DayOfYear - 1 + 7 - (int)d.DayOfWeek) / 7 is var n && n == 0 && mode == 2 ? Week(new DateTime(d.Year - 1, 12, 31), 2) : n;
        DateTime first = ISOWeek.ToDateTime(d.Year, 1, DayOfWeek.Monday);
        return d.Date < first ? 0L : (long)(d.Date - first).TotalDays / 7 + 1;
    }
    private static object YearWeek(DateTime d, int mode) => (mode & 1) != 0 ? ISOWeek.GetYear(d) * 100L + ISOWeek.GetWeekOfYear(d)
        : (Week(d, 0) is 0L ? d.Year - 1 : d.Year) * 100L + (long)Week(d, 2);

    private static TimeSpan? Zone(DateTime d, string name)
    {
        if (name.Length > 1 && name[0] is '+' or '-' && TimeSpan.TryParse(name[1..], CultureInfo.InvariantCulture, out TimeSpan t)) return name[0] == '-' ? -t : t;
        if (name.Equals("SYSTEM", StringComparison.OrdinalIgnoreCase)) return TimeZoneInfo.Local.GetUtcOffset(d);
        return TimeZoneInfo.TryFindSystemTimeZoneById(name, out TimeZoneInfo? zone) ? zone.GetUtcOffset(DateTime.SpecifyKind(d, DateTimeKind.Unspecified)) : null;
    }

    private static string? Read(string s, string format)
    {
        int at = 0, year = 0, month = 1, day = 1, hour = 0, minute = 0, second = 0;
        bool dated = false, timed = false, evening = false, morning = false;
        int? Number(int most) { int from = at; while (at < s.Length && at - from < most && char.IsAsciiDigit(s[at])) at++; return at > from ? int.Parse(s.AsSpan(from, at - from), CultureInfo.InvariantCulture) : null; }
        int? Named(string[] names) { for (int i = 0; i < 12; i++) if (string.Compare(s, at, names[i], 0, names[i].Length, StringComparison.OrdinalIgnoreCase) == 0) { at += names[i].Length; return i + 1; } return null; }
        format = format.Replace("%T", "%H:%i:%s").Replace("%r", "%h:%i:%s %p");
        for (int i = 0; i < format.Length; i++)
        {
            if (format[i] != '%' || i + 1 == format.Length)
            {
                if (char.IsWhiteSpace(format[i])) { while (at < s.Length && char.IsWhiteSpace(s[at])) at++; continue; }
                if (at >= s.Length || s[at++] != format[i]) return null;
                continue;
            }
            char c = format[++i];
            int? n = c switch
            {
                'Y' => Number(4), 'M' => Named(CultureInfo.InvariantCulture.DateTimeFormat.MonthNames), 'b' => Named(CultureInfo.InvariantCulture.DateTimeFormat.AbbreviatedMonthNames), 'f' => Number(6),
                'p' => string.Compare(s, at, "PM", 0, 2, StringComparison.OrdinalIgnoreCase) == 0 ? 1 : string.Compare(s, at, "AM", 0, 2, StringComparison.OrdinalIgnoreCase) == 0 ? 0 : null, _ => Number(2),
            };
            if (n is not { } v) return null;
            switch (c)
            {
                case 'Y': (year, dated) = (v, true); break;
                case 'y': (year, dated) = (v < 70 ? 2000 + v : 1900 + v, true); break;
                case 'm' or 'c' or 'M' or 'b': (month, dated) = (v, true); break;
                case 'd' or 'e': (day, dated) = (v, true); break;
                case 'H' or 'k' or 'h' or 'I': (hour, timed) = (v, true); break;
                case 'i': (minute, timed) = (v, true); break;
                case 's' or 'S': (second, timed) = (v, true); break;
                case 'p': at += 2; (evening, morning) = (v == 1, v == 0); break;
                case 'f': break;
                default: return null;
            }
        }
        if (evening && hour < 12) hour += 12; else if (morning && hour == 12) hour = 0;
        if (hour > 23 || minute > 59 || second > 59) return null;
        if (!dated) return timed ? Hours(new TimeSpan(hour, minute, second)) : null;
        if (year is < 1 or > 9999 || month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month)) return null;
        return Write(new DateTime(year, month, day, hour, minute, second), onlyDay: !timed);
    }

    // ---------------------------------------------------------------- inside of a JSON

    private static string Text(JsonNode? n) => n?.ToJsonString(Tight) ?? "null";
    private static JsonNode? Part(object? v) => v switch
    {
        null => null, long l => l, double d => d, bool b => b, _ when Str(v).TrimStart() is ['{' or '[', ..] && Json(Str(v)) is { } n => n, _ => JsonValue.Create(Str(v)),
    };
    private static JsonNode? At(JsonNode? all, string path) => Find(all, path, out JsonNode? n) ? n : null;
    private static IEnumerable<JsonNode?> Each(JsonNode? n) => n as IEnumerable<JsonNode?> ?? [n];
    private static long Depth(JsonNode? n) => n switch { JsonArray { Count: > 0 } l => 1 + l.Max(Depth), JsonObject { Count: > 0 } o => 1 + o.Max(p => Depth(p.Value)), _ => 1 };

    /// <summary>$, $.name, $."a name", $[0], $[last], one after the other. Without the ones that mean several places at once.</summary>
    private static bool Find(JsonNode? all, string path, out JsonNode? found)
    {
        found = all;
        path = path.Trim();
        if (path.Length == 0 || path[0] != '$') throw new SqlException($"'{path}' is not a path of JSON: it begins with $");
        foreach (Match step in Steps.Matches(path[1..]))
        {
            if (step.Groups["bad"].Success) throw new SqlException($"'{path}' is not a path of JSON that is understood here");
            if (step.Groups["at"].Value is { Length: > 0 } at)
            {
                int i = at == "last" ? (found as JsonArray)?.Count - 1 ?? 0 : int.Parse(at, CultureInfo.InvariantCulture);
                if (found is JsonArray l) { if (i < 0 || i >= l.Count) return false; found = l[i]; }
                else if (i != 0) return false;
            }
            else if (found is not JsonObject o || !o.TryGetPropertyValue(step.Groups["quoted"].Success ? step.Groups["quoted"].Value : step.Groups["name"].Value, out found)) return false;
        }
        return true;
    }
    private static readonly Regex Steps = new("""\."(?<quoted>[^"]*)"|\.(?<name>[\p{L}_$][\p{L}\p{N}_$]*)|\[\s*(?<at>\d{1,9}|last)\s*\]|(?<bad>.)""", RegexOptions.Compiled | RegexOptions.Singleline);

    private static JsonNode? Merge(JsonNode? a, JsonNode? b)
    {
        if (a is JsonObject x && b is JsonObject y)
        {
            foreach ((string key, JsonNode? v) in y.ToArray()) x[key] = x.TryGetPropertyValue(key, out JsonNode? was) ? Merge(was?.DeepClone(), v?.DeepClone()) : v?.DeepClone();
            return x;
        }
        return new JsonArray([.. Each(a is JsonObject ? new JsonArray(a.DeepClone()) : a).Concat(Each(b is JsonObject ? new JsonArray(b.DeepClone()) : b)).Select(n => n?.DeepClone())]);
    }

    private static IEnumerable<string> Search(JsonNode? n, string path, Regex what) => n switch
    {
        JsonObject o => o.SelectMany(p => Search(p.Value, path + (Regex.IsMatch(p.Key, @"^[\p{L}_$][\p{L}\p{N}_$]*$") ? "." + p.Key : $".\"{p.Key}\""), what)),
        JsonArray l => l.SelectMany((v, i) => Search(v, $"{path}[{i}]", what)),
        JsonValue v when v.GetValueKind() == JsonValueKind.String && what.IsMatch(v.GetValue<string>()) => [path],
        _ => [],
    };
}
