using System.Globalization;
using System.Text;

namespace ScarlettServer.Services.Net;

/// <summary>
/// The life of the shared vehicles and pedestrians, one line of JSON for each thing that happens: who asked, what was answered, who
/// was told of it, and why it went away. The names are those of scarlett_world.jsonl, the log that each game writes, and the time is
/// the one that the server gives to them, so all of them can be read as one.
/// </summary>
public sealed class EntityJournal(Action<string> write, Func<long>? clock = null)
{
    private readonly Func<long> _clock = clock ?? (() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

    /// <summary>"tag" is what to filter by: car, npc, cell, server.</summary>
    public Line Begin(string tag, string what) => new(_clock(), tag, what);
    public void Write(Line line) => write(line.End());

    public static string Short(string id) => id.Length > 8 ? id[..8] : id;

    public sealed class Line
    {
        private readonly StringBuilder _s = new(256);

        internal Line(long time, string tag, string what) =>
            _s.Append("{\"t\":").Append(time).Append(",\"at\":\"server\",\"tag\":\"").Append(tag).Append("\",\"ev\":\"").Append(what).Append('"');

        public Line Text(string name, string value)
        {
            Name(name).Append('"');
            foreach (char c in value)
            {
                if (c is '"' or '\\') _s.Append('\\');
                if (c >= ' ') _s.Append(c);
            }
            _s.Append('"');
            return this;
        }
        public Line Id(string name, string player) => Text(name, Short(player));
        public Line Int(string name, long value) { Name(name).Append(value); return this; }
        public Line Num(string name, double value, string format = "F1")
        {
            Name(name).Append((double.IsFinite(value) ? value : 0).ToString(format, CultureInfo.InvariantCulture));
            return this;
        }
        public Line Hex(string name, ulong value) { Name(name).Append("\"0x").Append(value.ToString("X", CultureInfo.InvariantCulture)).Append('"'); return this; }
        /// <summary>Already written as JSON.</summary>
        public Line Raw(string name, string json) { Name(name).Append(json); return this; }

        internal string End() => _s.Append('}').ToString();
        private StringBuilder Name(string name) => _s.Append(",\"").Append(name).Append("\":");
    }
}
