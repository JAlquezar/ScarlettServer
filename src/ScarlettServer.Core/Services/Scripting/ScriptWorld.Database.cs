using ScarlettServer.Services.Database;

namespace ScarlettServer.Services.Scripting;

/// <summary>
/// The queries of the scripts. What a script asks runs in the threads of the database, and the answer comes back to the machine that
/// asked as a "#sql" event. The names that the resources of FiveM know, MySQL.* and exports.oxmysql, are written in Lua over this.
/// </summary>
public sealed partial class ScriptWorld
{
    private readonly Dictionary<long, (uint Owner, DatabaseService.Hold Hold)> _holds = [];
    private long _lastHold;

    private DatabaseService Database => _s.Database ?? throw new ScriptCallException("this server has no database");

    private void DefineDatabase()
    {
        // (ticket, transaction or 0, what, sql, parameters). The answer comes later.
        Define("ScarlettDbSubmit", (ResourceVm vm, ref MpReader a) =>
        {
            long ticket = a.ReadInt(), hold = a.ReadInt();
            string what = a.ReadString();
            object? sql = a.End ? null : MessagePackCodec.Decode(a.ReadRaw()), given = a.End ? null : MessagePackCodec.Decode(a.ReadRaw());
            uint instance = vm.Instance;
            void Answer(object? value, string? error) => Post(() => AnswerQuery(instance, ticket, value, error));
            if (what == "begin")
            {
                Database.Begin((held, error) => Post(() =>
                {
                    if (held is null) { AnswerQuery(instance, ticket, null, error); return; }
                    long number = ++_lastHold;
                    if (Find(instance) is null) { DatabaseService.End(held, false, (_, _) => { }); return; }
                    _holds[number] = (instance, held);
                    AnswerQuery(instance, ticket, number, null);
                }));
                return Nothing;
            }
            if (hold == 0) { Database.Submit(WorkOf(what, sql, given), Answer, $"{vm.Name}: {Brief(sql)}"); return Nothing; }
            if (!_holds.TryGetValue(hold, out var mine) || mine.Owner != instance) throw new ScriptCallException("that transaction is over");
            if (what is "keep" or "undo") { _holds.Remove(hold); DatabaseService.End(mine.Hold, what == "keep", Answer); }
            else mine.Hold.Run(WorkOf(what, sql, given), Answer);
            return Nothing;
        });
        // The same without a thread that can wait: JavaScript, or the first lines of a file.
        Define("ScarlettDbNow", (ResourceVm vm, ref MpReader a) =>
        {
            string what = a.ReadString();
            object? sql = MessagePackCodec.Decode(a.ReadRaw()), given = a.End ? null : MessagePackCodec.Decode(a.ReadRaw());
            return RunNow(vm, what, sql, given, columns: true);
        });
        // For JavaScript, that gets one value and has to know if it went wrong.
        Define("ScarlettDbAll", (ResourceVm vm, ref MpReader a) =>
        {
            string what = a.ReadString();
            object? sql = MessagePackCodec.Decode(a.ReadRaw()), given = a.End ? null : MessagePackCodec.Decode(a.ReadRaw());
            var w = new MpWriter().Array(1).Map(3);
            try
            {
                object? value = Database.Now(WorkOf(what, sql, given), $"{vm.Name}: {Brief(sql)}");
                WriteAnswer(w.Text("error").Raw(MpWriter.Nil).Text("value"), value);
                WriteColumns(w.Text("columns"), value);
            }
            catch (SqlException ex) { w.Text("error").Text(ex.Message).Text("value").Raw(MpWriter.Nil).Text("columns").Raw(MpWriter.Nil); }
            return w.ToArray();
        });
        // The two of VI-MP. They answer at once, and the first one takes a whole file of SQL.
        Define("VimpDbQuery", (ResourceVm vm, ref MpReader a) =>
        {
            string sql = a.ReadString();
            return RunNow(vm, "several", sql, a.End ? null : MessagePackCodec.Decode(a.ReadRaw()), columns: true);
        });
        Define("VimpDbTransaction", (ResourceVm vm, ref MpReader a) =>
        {
            object? list = MessagePackCodec.Decode(a.ReadRaw()), shared = a.End ? null : MessagePackCodec.Decode(a.ReadRaw());
            try { Database.Now(WorkOf("transaction", list, shared), vm.Name); return MpWriter.One(true); }
            catch (SqlException ex) { return new MpWriter().Array(2).Bool(false).Text(ex.Message).ToArray(); }
        });
    }

    private byte[] RunNow(ResourceVm vm, string what, object? sql, object? given, bool columns)
    {
        try
        {
            object? value = Database.Now(WorkOf(what, sql, given), $"{vm.Name}: {Brief(sql)}");
            var w = new MpWriter();
            WriteAnswer(w.Array(columns ? 2 : 1), value);
            if (columns) WriteColumns(w, value);
            return w.ToArray();
        }
        catch (SqlException ex) { throw new ScriptCallException(ex.Message); }
    }

    private void AnswerQuery(uint instance, long ticket, object? value, string? error)
    {
        if (Find(instance) is not { } r) return;
        var args = new MpWriter().Array(4).Int(ticket).Bool(error is null);
        if (error is not null) args.Text(error).Raw(MpWriter.Nil);
        else { WriteAnswer(args, value); WriteColumns(args, value); }
        Enter(r, VmEntry.Event, new MpWriter().Array(4).Text("#sql").Text("").Bool(false).TextBytes(args.ToArray()).ToArray());
    }

    /// <summary>A resource that stops in the middle of a transaction does not keep half of it.</summary>
    private void HoldsWithout(uint instance)
    {
        foreach ((long number, (uint owner, DatabaseService.Hold hold)) in _holds.ToArray())
            if (owner == instance) { _holds.Remove(number); DatabaseService.End(hold, false, (_, _) => { }); }
    }

    private static string Brief(object? sql)
    {
        string text = string.Join(' ', (sql as string ?? "several").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return text.Length > 200 ? text[..200] + "..." : text;
    }

    private static Func<ISqlSession, object?> WorkOf(string what, object? sql, object? given) => what switch
    {
        "query" => s => s.Run(Text(sql), SqlParameters.From(given)),
        "several" => s => s.Run(Text(sql), SqlParameters.From(given), several: true),
        // The same query with each list of values.
        "many" => s => (given as IReadOnlyList<object?> ?? []).Select(one => s.Run(Text(sql), SqlParameters.From(one))).ToList(),
        "transaction" => s => { DatabaseService.Together(s, Steps(sql, given)); return true; },
        "ping" => _ => true,
        _ => throw new ScriptCallException($"'{what}' is not something that the database does"),
    };

    private static string Text(object? sql) => sql as string ?? throw new SqlException("a query is a text");

    /// <summary>{ sql, sql } with the same values for all, or { { query = sql, values = {...} } }, or { { sql, {...} } }.</summary>
    private static List<(string, SqlParameters)> Steps(object? list, object? shared)
    {
        if (list is not IReadOnlyList<object?> all) throw new SqlException("a transaction is a list of queries");
        return all.Select(step => step switch
        {
            string sql => (sql, SqlParameters.From(shared)),
            IReadOnlyList<object?> { Count: > 0 } pair => (Text(pair[0]), SqlParameters.From(pair.Count > 1 ? pair[1] : null)),
            IReadOnlyDictionary<string, object?> map => (Text(map.GetValueOrDefault("query") ?? map.GetValueOrDefault("sql")), SqlParameters.From(map.GetValueOrDefault("values") ?? map.GetValueOrDefault("parameters") ?? map.GetValueOrDefault("params") ?? shared)),
            _ => throw new SqlException("a step of the transaction is not a query"),
        }).ToList();
    }

    // ---------------------------------------------------------------- the answer

    private static void WriteAnswer(MpWriter w, object? value)
    {
        switch (value)
        {
            case List<SqlAnswer> many:
                w.Array(many.Count);
                foreach (SqlAnswer one in many) { w.Array(2); WriteAnswer(w, one); WriteColumns(w, one); }
                break;
            case SqlAnswer { Columns: null } done:
                w.Map(4).Text("affectedRows").Int(done.Affected).Text("insertId").Int(done.InsertId).Text("changedRows").Int(done.Affected).Text("warningStatus").Int(0);
                break;
            case SqlAnswer rows:
                w.Array(rows.Rows.Count);
                // Two columns with the same name: the last one stays, as in FiveM.
                int[] kept = Enumerable.Range(0, rows.Columns.Length).Where(i => Array.LastIndexOf(rows.Columns, rows.Columns[i]) == i).ToArray();
                byte[][] names = rows.Columns.Select(n => new MpWriter().Text(n).ToArray()).ToArray();
                foreach (object?[] row in rows.Rows)
                {
                    w.Map(kept.Count(i => row[i] is not null));
                    foreach (int i in kept) if (row[i] is { } cell) WriteCell(w.Raw(names[i]), cell);
                }
                break;
            default: WriteCell(w, value); break;
        }
    }

    private static void WriteCell(MpWriter w, object? cell) => _ = cell switch
    {
        null => w.Raw(MpWriter.Nil), bool b => w.Bool(b), long l => w.Int(l), double d => w.Number(d), byte[] raw => w.TextBytes(raw), _ => w.Text(cell.ToString()),
    };

    private static void WriteColumns(MpWriter w, object? value)
    {
        if (value is not SqlAnswer { Columns: { } names }) { w.Raw(MpWriter.Nil); return; }
        w.Array(names.Length);
        foreach (string n in names) w.Text(n);
    }
}
