using System.Globalization;

namespace ScarlettServer.Services.Database;

/// <summary>Where a MySQL or MariaDB server is. The two ways of writing it are the ones that the resources of FiveM document.</summary>
public sealed record MySqlAddress(string Host, int Port, string User, string Password, string Database, bool Tls, bool AnyCertificate)
{
    // The generated one would print the password.
    public override string ToString() => $"{Host}:{Port}/{Database}";

    /// <summary>"mysql://user:password@host:port/database?ssl=true", or "server=...;uid=...;password=...;database=...".</summary>
    public static MySqlAddress Parse(string text)
    {
        var o = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string t = text.Trim();
        int start = t.IndexOf("://", StringComparison.Ordinal);
        if (start > 0)
        {
            // By hand: a password may have characters that an address does not admit.
            string rest = t[(start + 3)..];
            int at = rest.LastIndexOf('@'), slash = rest.IndexOf('/', Math.Max(at, 0)), query = rest.IndexOf('?', Math.Max(at, 0));
            if (at >= 0)
            {
                string who = rest[..at];
                int colon = who.IndexOf(':');
                o["user"] = Uri.UnescapeDataString(colon < 0 ? who : who[..colon]);
                if (colon >= 0) o["password"] = Uri.UnescapeDataString(who[(colon + 1)..]);
            }
            int end = slash >= 0 ? slash : query >= 0 ? query : rest.Length;
            string place = rest[(at + 1)..end];
            int port = place.LastIndexOf(':');
            o["host"] = port > 0 ? place[..port] : place;
            if (port > 0) o["port"] = place[(port + 1)..];
            if (slash >= 0) o["database"] = Uri.UnescapeDataString(rest[(slash + 1)..(query >= 0 ? query : rest.Length)]);
            foreach (string pair in query < 0 ? [] : rest[(query + 1)..].Split('&'))
                if (pair.IndexOf('=') is > 0 and var equal) o[pair[..equal]] = Uri.UnescapeDataString(pair[(equal + 1)..]);
        }
        else
            foreach (string pair in t.Split(';', StringSplitOptions.RemoveEmptyEntries))
                if (pair.IndexOf('=') is > 0 and var equal) o[pair[..equal].Trim().Replace(" ", "")] = pair[(equal + 1)..].Trim();

        string First(string other, params string[] names) => names.Select(n => o.GetValueOrDefault(n)).FirstOrDefault(v => !string.IsNullOrEmpty(v)) ?? other;
        string database = First("", "database", "db", "initialcatalog"), tls = First("", "ssl", "sslmode", "usessl").ToLowerInvariant();
        if (database.Length == 0) throw new SqlException("the connection string does not say which database");
        if (!int.TryParse(First("3306", "port"), NumberStyles.None, CultureInfo.InvariantCulture, out int number) || number is < 1 or > 65535) throw new SqlException("the port of the connection string is not valid");
        bool any = tls.Contains("rejectunauthorized") && tls.Contains("false") || tls is "preferred" or "required";
        return new MySqlAddress(First("127.0.0.1", "host", "server", "datasource"), number, First("root", "user", "uid", "userid", "username"), First("", "password", "pwd"), database,
            tls.Length > 0 && tls is not ("false" or "0" or "none" or "disabled"), any);
    }
}
