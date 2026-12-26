using System.Globalization;
using System.IO;
using System.Net.Sockets;
using System.Text;

namespace ScarlettServer.Services.Database;

/// <summary>A conversation with the MySQL or MariaDB server of the owner. The queries arrive there as the resource wrote them.</summary>
public sealed class MySqlSession : ISqlSession
{
    private const byte Quit = 1, Query = 3, Ping = 14;
    private const int MaxRows = 200_000, BinaryCharset = 63, NoBackslashStatus = 0x200;
    private const long LongIdle = 30_000;

    private readonly MySqlWire _wire;
    private long _lastMs = Environment.TickCount64;

    public MySqlSession(MySqlAddress to)
    {
        try { _wire = new MySqlWire(to, TimeSpan.FromSeconds(60)); }
        catch (Exception ex) when (ex is SocketException or IOException or System.Security.Authentication.AuthenticationException) { throw new SqlException($"{to}: {ex.Message}"); }
        About = $"{(_wire.Version.Contains("MariaDB", StringComparison.OrdinalIgnoreCase) ? "MariaDB" : "MySQL")} {_wire.Version.Split('-').FirstOrDefault(p => p.Contains('.') && p != "5.5.5")} at {to}";
        Alive = true;
    }

    public string About { get; }
    public bool Alive { get; private set; }

    public SqlAnswer Run(string sql, SqlParameters parameters, bool several = false)
    {
        List<List<SqlToken>> all = SqlText.Split(sql);
        if (all.Count > 1 && !several) throw new SqlException("only one statement in each query");
        if (all.Count > 1 && parameters.Any) throw new SqlException("several statements cannot have parameters");
        SqlAnswer last = SqlAnswer.Nothing;
        try
        {
            // The server closes the conversations that are silent for hours: better to know it before than with a query lost.
            if (Environment.TickCount64 - _lastMs > LongIdle) { _wire.Ask(Ping, []); Ok(_wire.Receive()); }
            foreach (List<SqlToken> one in all)
            {
                _wire.Ask(Query, Encoding.UTF8.GetBytes(Write(one, parameters)));
                last = Read();
            }
            _lastMs = Environment.TickCount64;
            return last;
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException)
        {
            Alive = false;
            throw new SqlException($"the connection with the database was lost: {ex.Message}");
        }
    }

    // ---------------------------------------------------------------- the question

    private string Write(List<SqlToken> tokens, SqlParameters parameters)
    {
        var o = new StringBuilder();
        int next = 0;
        foreach (SqlToken t in tokens)
        {
            if (t.Gap && o.Length > 0) o.Append(' ');
            if (t.Kind != SqlKind.Parameter) { o.Append(t.Raw); continue; }
            // "@total" that nobody gave is a variable of MySQL.
            if (t.Raw[0] == '@' && !Given(parameters, t)) { o.Append(t.Raw); continue; }
            object? value = parameters.Of(t, ref next);
            if (t.Raw == "??") o.AppendJoin(", ", (value as IReadOnlyList<object?> ?? [value]).Select(n => Name(n?.ToString() ?? "")));
            else Hole(o, value);
        }
        return o.ToString();
    }

    private static bool Given(SqlParameters p, SqlToken t) => p.Names.ContainsKey(t.Raw) || p.Names.ContainsKey(t.Value) || p.Names.ContainsKey(":" + t.Value);
    private static string Name(string n) => "`" + n.Replace("`", "``") + "`";

    private void Hole(StringBuilder o, object? value)
    {
        if (value is IReadOnlyList<object?> list)
        {
            if (list.Count == 0) { o.Append("NULL"); return; }
            for (int i = 0; i < list.Count; i++)
            {
                if (i > 0) o.Append(", ");
                bool row = list[i] is IReadOnlyList<object?>;
                if (row) o.Append('(');
                Hole(o, list[i]);
                if (row) o.Append(')');
            }
            return;
        }
        if (value is IDictionary<string, object?> map)
        {
            int i = 0;
            foreach ((string key, object? one) in map) { if (i++ > 0) o.Append(", "); o.Append(Name(key)).Append(" = "); Hole(o, SqlValue.Flat(one)); }
            return;
        }
        switch (SqlValue.Flat(value))
        {
            case null: o.Append("NULL"); break;
            case bool b: o.Append(b ? '1' : '0'); break;
            case long l: o.Append(l.ToString(CultureInfo.InvariantCulture)); break;
            case double d: o.Append(double.IsFinite(d) ? d.ToString("R", CultureInfo.InvariantCulture) : "NULL"); break;
            case byte[] raw: o.Append("X'").Append(Convert.ToHexString(raw)).Append('\''); break;
            case var text: Text(o, (string)text); break;
        }
    }

    private void Text(StringBuilder o, string s)
    {
        o.Append('\'');
        if (_wire.NoBackslashes) o.Append(s.Replace("'", "''"));
        else
            foreach (char c in s)
                _ = c switch { '\0' => o.Append("\\0"), '\n' => o.Append("\\n"), '\r' => o.Append("\\r"), '\x1a' => o.Append("\\Z"), '\'' => o.Append("\\'"), '"' => o.Append("\\\""), '\\' => o.Append("\\\\"), _ => o.Append(c) };
        o.Append('\'');
    }

    // ---------------------------------------------------------------- the answer

    private readonly record struct Column(string Name, int Charset, uint Length, byte Type, int Flags);

    private SqlAnswer Ok(byte[] packet)
    {
        var p = new MySqlWire.Packet(packet);
        if (p.Peek == 0xFF) throw p.Error();
        p.Skip(1);
        long affected = (long)p.Long(), id = (long)p.Long();
        if (p.Left >= 2) _wire.NoBackslashes = ((int)p.Number(2) & NoBackslashStatus) != 0;
        return new SqlAnswer(null, [], affected, id);
    }

    private SqlAnswer Read()
    {
        byte[] first = _wire.Receive();
        var p = new MySqlWire.Packet(first);
        if (p.Peek is 0 or 0xFF) return Ok(first);
        if (p.Peek == 0xFB)
        {
            // LOAD DATA LOCAL: the server asks for a file of this computer. It gets nothing.
            _wire.Send([]);
            _wire.Receive();
            throw new SqlException("LOAD DATA LOCAL is not allowed");
        }
        var columns = new Column[(int)p.Long()];
        for (int i = 0; i < columns.Length; i++)
        {
            p = new MySqlWire.Packet(_wire.Receive());
            for (int s = 0; s < 4; s++) p.Field();
            string name = Encoding.UTF8.GetString(p.Field() ?? []);
            p.Field();
            p.Skip(1);
            columns[i] = new Column(name, (int)p.Number(2), (uint)p.Number(4), p.Byte(), (int)p.Number(2));
        }
        End(_wire.Receive());
        var rows = new List<object?[]>();
        bool tooMany = false;
        while (true)
        {
            byte[] packet = _wire.Receive();
            p = new MySqlWire.Packet(packet);
            if (packet.Length < 9 && packet.Length > 0 && packet[0] == 0xFE) { End(packet); break; }
            if (packet.Length > 0 && packet[0] == 0xFF) throw p.Error();
            if (tooMany |= rows.Count >= MaxRows) continue;  // the rest has to be read, or the next answer would start in the middle
            var row = new object?[columns.Length];
            for (int c = 0; c < columns.Length; c++) row[c] = p.Field() is { } raw ? Cell(columns[c], raw) : null;
            rows.Add(row);
        }
        if (tooMany) throw new SqlException($"more than {MaxRows} rows: use LIMIT");
        return new SqlAnswer(columns.Select(c => c.Name).ToArray(), rows);
    }

    private void End(byte[] packet) { if (packet.Length >= 5) _wire.NoBackslashes = ((packet[3] | packet[4] << 8) & NoBackslashStatus) != 0; }

    /// <summary>As the scripts of FiveM get them: tinyint(1) as true or false, and dates in milliseconds.</summary>
    private static object? Cell(Column c, byte[] raw)
    {
        string Text() => Encoding.UTF8.GetString(raw);
        switch (c.Type)
        {
            case 1 when c.Length == 1: return raw.Length > 0 && raw[0] != '0';
            case 1 or 2 or 3 or 8 or 9 or 13: return long.TryParse(Text(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long n) ? n : Number(Text());
            case 0 or 4 or 5 or 246: return Number(Text());
            case 7 or 10 or 12: return SqlValue.Milliseconds(Text());
            case 16: return raw.Length == 1 && c.Length == 1 ? raw[0] != 0 : raw.Aggregate(0L, (sum, b) => sum << 8 | b);
            case >= 249 and <= 254 or 15 when c.Charset == BinaryCharset: return raw;
            default: return Text();
        }
    }

    private static object? Number(string s) => !double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? s : d == Math.Floor(d) && Math.Abs(d) < 1L << 53 ? (long)d : d;

    public void Dispose()
    {
        if (Alive)
        {
            Alive = false;
            try { _wire.Ask(Quit, []); }
            catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException) { /* it was already closed */ }
        }
        _wire.Dispose();
    }
}
