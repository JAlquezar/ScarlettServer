using System.Collections.Concurrent;
using System.Diagnostics;

namespace ScarlettServer.Services.Database;

/// <summary>
/// The database of the resources. It opens with the first query: SQLite in a file of the server, or the MySQL or MariaDB of the
/// connection string. The queries run in their own threads, so a slow one does not stop the game.
/// </summary>
public sealed class DatabaseService : IDisposable
{
    /// <summary>The names that the resources of FiveM already use.</summary>
    public const string AddressSetting = "mysql_connection_string", FileSetting = "scarlett_db";
    private const int MySqlWorkers = 4, SlowMs = 500;
    private static readonly TimeSpan HoldLimit = TimeSpan.FromSeconds(30), NowLimit = TimeSpan.FromSeconds(10);

    internal sealed record Job(Func<ISqlSession, object?> Work, Action<object?, string?> Done, string What, long Turn = 0);

    private readonly string _file;
    private readonly Func<string, string?> _setting;
    private readonly Action<string, string> _log;
    private readonly object _gate = new();
    private BlockingCollection<Job>? _jobs;
    private List<Thread> _workers = [];
    private int _open;
    private readonly List<long> _alone = [];
    private long _lastTurn;
    private long _queries, _errors, _toldMs;

    public DatabaseService(string file, Func<string, string?> setting, Action<string, string> log) => (_file, _setting, _log) = (file, setting, log);

    public bool Enabled { get; set; } = true;
    public string About { get; private set; } = "not used yet";
    public string Status => $"{(Enabled ? About : "off")} | queries={Interlocked.Read(ref _queries)} errors={Interlocked.Read(ref _errors)}";
    /// <summary>What is kept in a file next to the server, for its backups. Null when another server has it.</summary>
    public string FilePath => _file;

    /// <summary>Runs something in one of the threads of the database, that calls when it ends with the result or the error.</summary>
    /// <param name="alone">What is asked for after it waits until it ends: the tables, before the resources that use them.</param>
    public void Submit(Func<ISqlSession, object?> work, Action<object?, string?> done, string what = "", bool alone = false)
    {
        if (!Enabled) { done(null, "the database is off (/db on)"); return; }
        lock (_gate)
        {
            _jobs ??= Start();
            long turn = ++_lastTurn;
            if (alone) _alone.Add(turn);
            _jobs.Add(new Job(work, done, what, turn));
        }
    }

    /// <summary>The same for who cannot wait in another way. It stops the thread that calls.</summary>
    public object? Now(Func<ISqlSession, object?> work, string what = "")
    {
        using var ready = new ManualResetEventSlim();
        object? result = null;
        string? error = null;
        Submit(work, (r, e) => { (result, error) = (r, e); try { ready.Set(); } catch (ObjectDisposedException) { /* it did not wait so long */ } }, what);
        if (!ready.Wait(NowLimit)) throw new SqlException("the database is taking too long");
        return error is null ? result : throw new SqlException(error);
    }

    private BlockingCollection<Job> Start()
    {
        MySqlAddress? to = _setting(AddressSetting) is { Length: > 0 } address ? MySqlAddress.Parse(address) : null;
        string file = _setting(FileSetting) is "off" or ":memory:" ? ":memory:" : _file;
        var jobs = new BlockingCollection<Job>();
        // One file has one writer. A server of databases is made for several at once.
        _workers = Enumerable.Range(0, to is null ? 1 : MySqlWorkers).Select(i => new Thread(() => Work(jobs, to is null ? () => new SqliteSession(file) : () => new MySqlSession(to))) { IsBackground = true, Name = $"database {i + 1}" }).ToList();
        foreach (Thread t in _workers) t.Start();
        return jobs;
    }

    private void Work(BlockingCollection<Job> jobs, Func<ISqlSession> open)
    {
        ISqlSession? session = null;
        foreach (Job job in jobs.GetConsumingEnumerable())
        {
            object? result = null;
            string? error = null;
            lock (_gate) while (_alone.Exists(turn => turn < job.Turn)) Monitor.Wait(_gate);
            long start = Stopwatch.GetTimestamp();
            try
            {
                if (session is not { Alive: true })
                {
                    session?.Dispose();
                    session = Open(open);
                    if (Interlocked.Increment(ref _open) == 1) _log("INFO", $"Database ready: {session.About}");
                    About = session.About;
                }
                Interlocked.Increment(ref _queries);
                result = job.Work(session);
            }
            // Whatever happens in a query is told to whoever asked, and the thread goes on for the others.
            catch (Exception ex) { error = ex.Message; Interlocked.Increment(ref _errors); }
            finally { lock (_gate) if (_alone.Remove(job.Turn)) Monitor.PulseAll(_gate); }
            double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (ms > SlowMs && job.What.Length > 0) _log("WARN", $"Slow query ({ms:F0} ms): {job.What}");
            job.Done(result, error);
        }
        session?.Dispose();
    }

    /// <summary>An address or a password that is wrong is told once, and not with each query of each resource.</summary>
    private ISqlSession Open(Func<ISqlSession> open)
    {
        try { return open(); }
        catch (Exception ex)
        {
            long now = Environment.TickCount64, last = Interlocked.Read(ref _toldMs);
            if ((last == 0 || now - last > 60_000) && Interlocked.CompareExchange(ref _toldMs, now, last) == last) _log("ERROR", $"The database cannot be opened: {ex.Message}");
            throw;
        }
    }

    // ---------------------------------------------------------------- several queries that only count together

    /// <summary>A transaction in the hands of a script: a thread of the database is only for it until it ends.</summary>
    public sealed class Hold
    {
        internal readonly BlockingCollection<Job> Jobs = new();
        internal volatile bool Over;

        /// <summary>One more query inside, or the end of all when the work is null.</summary>
        internal bool Add(Job job)
        {
            if (Over) return false;
            try { Jobs.Add(job); return true; }
            catch (InvalidOperationException) { return false; }
        }
        public void Run(Func<ISqlSession, object?> work, Action<object?, string?> done) { if (!Add(new Job(work, done, ""))) done(null, "that transaction is over"); }
    }

    public void Begin(Action<Hold?, string?> ready) => Submit(session =>
    {
        var hold = new Hold();
        session.Run("BEGIN", SqlParameters.None);
        ready(hold, null);
        bool kept = false;
        long end = Environment.TickCount64 + (long)HoldLimit.TotalMilliseconds;
        while (!hold.Over && Environment.TickCount64 < end)
        {
            if (!hold.Jobs.TryTake(out Job? job, 200)) continue;
            object? result = null;
            string? error = null;
            try { result = job.Work(session); }
            catch (Exception ex) when (ex is SqlException or FormatException or OverflowException) { error = ex.Message; }
            if (hold.Over) kept = error is null;
            job.Done(result, error);
        }
        bool late = !hold.Over;
        hold.Over = true;
        hold.Jobs.CompleteAdding();
        foreach (Job left in hold.Jobs.GetConsumingEnumerable()) left.Done(null, "that transaction is over");
        if (!kept && session.Alive) session.Run("ROLLBACK", SqlParameters.None);
        if (late) _log("WARN", "A transaction was open for too long: nothing of it was kept.");
        return null;
    }, (_, error) => { if (error is not null) ready(null, error); });

    /// <summary>Keeps or undoes everything of a transaction.</summary>
    public static void End(Hold hold, bool keep, Action<object?, string?> done) =>
        hold.Run(session => { hold.Over = true; session.Run(keep ? "COMMIT" : "ROLLBACK", SqlParameters.None); return keep; }, done);

    /// <summary>All or nothing.</summary>
    public static void Together(ISqlSession session, IEnumerable<(string Sql, SqlParameters Parameters)> all)
    {
        session.Run("BEGIN", SqlParameters.None);
        try
        {
            foreach ((string sql, SqlParameters p) in all) session.Run(sql, p);
            session.Run("COMMIT", SqlParameters.None);
        }
        catch when (session.Alive) { session.Run("ROLLBACK", SqlParameters.None); throw; }
    }

    /// <summary>Closes the database. The next query opens it again, with the settings of then.</summary>
    public void Close()
    {
        List<Thread> workers;
        lock (_gate)
        {
            if (_jobs is null) return;
            _jobs.CompleteAdding();
            (_jobs, workers, _workers, _open, _toldMs) = (null, _workers, [], 0, 0);
        }
        foreach (Thread t in workers) if (t != Thread.CurrentThread) t.Join(TimeSpan.FromSeconds(5));
        About = "not used yet";
    }

    public void Dispose() => Close();
}
