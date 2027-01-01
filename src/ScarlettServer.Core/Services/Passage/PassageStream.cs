using System.Net.Sockets;

namespace ScarlettServer.Services.Passage;

/// <summary>A piece of what one side wrote, which goes whole in one packet. It stays until the other side says that it has it.</summary>
internal sealed class PassagePiece(PassageStream stream, long at, byte[] data, bool last)
{
    public readonly PassageStream Stream = stream;
    public readonly long At = at;
    public readonly byte[] Data = data;
    public readonly bool Last = last;
    public bool Arrived;
}

/// <summary>One connection inside the passage: what one side writes the other one reads, whole and in order.</summary>
public sealed class PassageStream
{
    /// <summary>What may be on its way before the other side says that it has read something.</summary>
    public const long FirstWindow = 128 * 1024;
    private const long MostWaiting = 512 * 1024;
    internal const int PieceBytes = PassageWire.FrameBytes - 16;

    private readonly PassageLink _link;
    private readonly long _window;
    private readonly SortedDictionary<long, byte[]> _early = [];
    private readonly Queue<byte[]> _ready = new();
    private int _readOfFirst;
    private long _given, _arrived, _lastAt = -1;
    private TaskCompletionSource? _reader, _writer;

    internal readonly Queue<PassagePiece> Fresh = new();
    internal long Written, MayWriteTo = FirstWindow, Promised;
    internal int Waiting;
    internal bool Ended, EndArrived, Broken, WindowOwed, InTurn;

    internal PassageStream(PassageLink link, uint id, long window)
    {
        (_link, Id, _window, Promised) = (link, id, window, FirstWindow);
        WindowOwed = window > FirstWindow;
    }

    public uint Id { get; }
    /// <summary>Whoever reads it or writes in it is waiting for the other side.</summary>
    public bool Waits { get { lock (_link.Gate) return _reader is not null || _writer is not null; } }
    internal long Window => _given + _window;
    internal bool Finished => EndArrived && Ended && _lastAt >= 0 && _given == _lastAt;

    /// <returns>0 when the other side said that there is no more.</returns>
    public async ValueTask<int> ReadAsync(Memory<byte> into)
    {
        while (true)
        {
            Task wait;
            lock (_link.Gate)
            {
                if (_ready.TryPeek(out byte[]? first))
                {
                    int n = Math.Min(into.Length, first.Length - _readOfFirst);
                    first.AsSpan(_readOfFirst, n).CopyTo(into.Span);
                    _readOfFirst += n;
                    _given += n;
                    if (_readOfFirst == first.Length) { _ready.Dequeue(); _readOfFirst = 0; }
                    if (Window - Promised > _window / 2 && !Broken) { WindowOwed = true; _link.Owe(this); }
                    _link.ForgetIfFinished(this);
                    return n;
                }
                if (Broken) throw new IOException("the passage was cut");
                if (_lastAt >= 0 && _given == _lastAt) { _link.ForgetIfFinished(this); return 0; }
                wait = (_reader = new(TaskCreationOptions.RunContinuationsAsynchronously)).Task;
            }
            await wait;
        }
    }

    public async ValueTask WriteAsync(ReadOnlyMemory<byte> data)
    {
        while (data.Length > 0)
        {
            Task? wait = null;
            lock (_link.Gate)
            {
                if (Broken || Ended) throw new IOException("the passage was cut");
                if (Waiting >= MostWaiting) wait = (_writer = new(TaskCreationOptions.RunContinuationsAsynchronously)).Task;
                else
                {
                    while (data.Length > 0 && Waiting < MostWaiting)
                    {
                        byte[] piece = data[..Math.Min(data.Length, PieceBytes)].ToArray();
                        data = data[piece.Length..];
                        Fresh.Enqueue(new(this, Written, piece, last: false));
                        Written += piece.Length;
                        Waiting += piece.Length;
                    }
                    _link.Write(this);
                }
            }
            if (wait is not null) await wait;
        }
    }

    /// <summary>This side does not write more. The other one may still write.</summary>
    public void End()
    {
        lock (_link.Gate)
        {
            if (Ended || Broken) return;
            Ended = true;
            Fresh.Enqueue(new(this, Written, [], last: true));
            _link.Write(this);
        }
    }

    public void Break() => _link.Break(this, tell: true);

    /// <returns>False when the other side sends what it may not.</returns>
    internal bool Take(long at, ReadOnlySpan<byte> data, bool last)
    {
        long end = at + data.Length;
        if (at < 0 || end > Promised || (_lastAt >= 0 && (end > _lastAt || (last && end != _lastAt)))) return false;
        if (last) _lastAt = end;
        if (data.Length > 0 && end > _arrived && !_early.ContainsKey(at)) _early[at] = data.ToArray();
        while (_early.Count > 0 && _early.First() is { } next && next.Key <= _arrived)
        {
            _early.Remove(next.Key);
            long skip = _arrived - next.Key;
            if (skip >= next.Value.Length) continue;
            _ready.Enqueue(skip == 0 ? next.Value : next.Value[(int)skip..]);
            _arrived = next.Key + next.Value.Length;
        }
        if (_ready.Count > 0 || (_lastAt >= 0 && _arrived == _lastAt)) WakeReader();
        return true;
    }

    internal void Delivered(PassagePiece piece)
    {
        Waiting -= piece.Data.Length;
        if (piece.Last) EndArrived = true;
        if (Waiting < MostWaiting / 2 && _writer is { } writer) { _writer = null; writer.TrySetResult(); }
    }

    internal void Cut()
    {
        Broken = true;
        Fresh.Clear();
        WakeReader();
        if (_writer is { } writer) { _writer = null; writer.TrySetResult(); }
    }

    private void WakeReader()
    {
        if (_reader is not { } reader) return;
        _reader = null;
        reader.TrySetResult();
    }
}

public static class PassageBridge
{
    /// <summary>Joins a connection of this computer with one of the passage until both sides end.</summary>
    public static async Task RunAsync(Socket here, PassageStream there)
    {
        using var _ = here;
        here.NoDelay = true;
        try
        {
            Task outwards = Task.Run(async () =>
            {
                var buffer = new byte[32 * 1024];
                while (await here.ReceiveAsync(buffer.AsMemory(), SocketFlags.None) is > 0 and int n) await there.WriteAsync(buffer.AsMemory(0, n));
                there.End();
            });
            Task inwards = Task.Run(async () =>
            {
                var buffer = new byte[32 * 1024];
                while (await there.ReadAsync(buffer) is > 0 and int n)
                    for (int sent = 0; sent < n;) sent += await here.SendAsync(buffer.AsMemory(sent, n - sent), SocketFlags.None);
                here.Shutdown(SocketShutdown.Send);
            });
            // If one of the two fails, the other one is waiting for somebody who left.
            await await Task.WhenAny(outwards, inwards);
            await Task.WhenAll(outwards, inwards);
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException)
        {
            there.Break();
        }
    }
}
