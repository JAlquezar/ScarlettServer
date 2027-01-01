using System.Globalization;

namespace ScarlettServer.Services.Downloads;

/// <summary>The piece of a file that somebody asks for (RFC 9110, 14). One piece: with several, or with one that is not understood, the file goes whole.</summary>
/// <param name="IsPart">False is the whole file.</param>
/// <param name="IsValid">False is a piece that the file does not have.</param>
public readonly record struct ByteRange(long From, long Length, bool IsPart, bool IsValid = true)
{
    /// <param name="ifRange">What the client has is of this version. If the file is another one now, it goes whole.</param>
    public static ByteRange Of(string? range, string? ifRange, string tag, long size)
    {
        var whole = new ByteRange(0, size, false);
        if (string.IsNullOrWhiteSpace(range) || !range.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase)) return whole;
        if (!string.IsNullOrWhiteSpace(ifRange) && ifRange.Trim() != tag) return whole;
        string[] ends = range["bytes=".Length..].Split('-');
        if (ends.Length != 2 || !Read(ends[0], out long? first) || !Read(ends[1], out long? last) || (first is null && last is null) || last < first) return whole;

        long from = first ?? Math.Max(0, size - last!.Value);
        long until = first is null || last is null ? size - 1 : Math.Min(last.Value, size - 1);
        return from > until ? new ByteRange(0, 0, true, false) : new ByteRange(from, until - from + 1, true);
    }

    private static bool Read(string text, out long? value)
    {
        value = null;
        if (text.Trim().Length == 0) return true;
        if (!long.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out long n)) return false;
        value = n;
        return true;
    }
}
