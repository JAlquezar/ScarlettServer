namespace ScarlettServer.Services.Scripting;

/// <param name="Version">Grows with each change, so that whoever looks knows if there is something new.</param>
/// <param name="CardId">0 without a form.</param>
public sealed record DoorView(int Version, string Message, int CardId, string Card);

public sealed record DoorVerdict(bool Allowed, string Reason);

/// <summary>A player that asks to come in while the resources decide. The scripts change it in their thread, and the HTTP side looks at it from its own.</summary>
public sealed class Door
{
    private readonly object _gate = new();
    private readonly TaskCompletionSource<DoorVerdict> _verdict = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private TaskCompletionSource _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private DoorView _view = new(0, "", 0, "");

    public Door(int number) => Number = number;

    /// <summary>The number that the scripts have for the player until it is in.</summary>
    public int Number { get; }
    public Task<DoorVerdict> Verdict => _verdict.Task;
    public DoorView View { get { lock (_gate) return _view; } }

    internal void Show(string message, int cardId, string card)
    {
        TaskCompletionSource before;
        lock (_gate)
        {
            if (_view.Message == message && _view.CardId == cardId) return;
            _view = new DoorView(_view.Version + 1, message, cardId, card);
            before = _changed;
            _changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }
        before.TrySetResult();
    }

    /// <summary>Only the first one counts.</summary>
    public bool Decide(bool allowed, string reason = "") => _verdict.TrySetResult(new DoorVerdict(allowed, reason));

    /// <summary>Until there is a verdict, or something that this version did not show, or the time is over.</summary>
    public async Task WaitAsync(int seen, TimeSpan time)
    {
        Task change;
        lock (_gate) { if (_view.Version != seen) return; change = _changed.Task; }
        await Task.WhenAny(_verdict.Task, change, Task.Delay(time)).ConfigureAwait(false);
    }
}
