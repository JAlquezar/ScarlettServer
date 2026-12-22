using System.Text;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services;

/// <summary>
/// Lets one person test both sides of a revive. The medic revives the player shortly after a death.
/// The patient collapses from time to time and gets up when the player revives it.
/// </summary>
public sealed class BotRescue(string botId, string name, Action<string> log)
{
    public const int AskAfterMs = 1500;
    public const int FirstCollapseMs = 6000;
    public const int BetweenCollapsesMs = 20_000;
    public const int StayDownMs = 8000;
    private const int GiveUpMs = 15_000;

    private string _patient = "";
    private long _diedMs;
    private bool _asked;
    private bool _revived;
    private long _changeMs;

    public void OnMessage(Snet2Tlv tlv, long nowMs)
    {
        if (tlv.Tag == (byte)Snet2Tag.NodeMovement && Snet2NodeCodecs.TryDecodeMovement(tlv.Payload, out Snet2MovementNode mv))
        {
            if (!BotSimulatorService.IsBotId(mv.PlayerId)) Watch(mv.PlayerId, mv.Health > 0, nowMs);
        }
        else if (tlv.Tag == (byte)Snet2Tag.LegacyTextTunnel)
        {
            string text = Encoding.UTF8.GetString(tlv.Payload);
            if (text.StartsWith("REVIVE:", StringComparison.Ordinal) && text.EndsWith("|" + botId, StringComparison.OrdinalIgnoreCase)) _revived = true;
        }
    }

    private void Watch(string playerId, bool alive, long nowMs)
    {
        if (_diedMs == 0)
        {
            if (!alive) (_patient, _diedMs, _asked) = (playerId, nowMs, false);
            return;
        }
        if (!alive || playerId != _patient) return;
        if (_asked) log($"Bot '{name}': {_patient} is up again, {(nowMs - _diedMs) / 1000.0:0.0} s after dying");
        _diedMs = 0;
    }

    /// <summary>The request to send now, if any.</summary>
    public string? StepMedic(long nowMs)
    {
        if (_diedMs == 0) return null;
        long since = nowMs - _diedMs;
        if (since > GiveUpMs)
        {
            log($"Bot '{name}': {_patient} did not get up");
            _diedMs = 0;
            return null;
        }
        if (_asked || since < AskAfterMs) return null;
        _asked = true;
        log($"Bot '{name}': revives {_patient}, {since / 1000.0:0.0} s after dying");
        return $"REVIVE:{botId}|{_patient}";
    }

    /// <summary>Whether the patient is on the ground now.</summary>
    public bool StepPatient(bool down, long nowMs)
    {
        if (_changeMs == 0) _changeMs = nowMs + FirstCollapseMs;
        if (down && _revived)
        {
            log($"Bot '{name}': revived after {(nowMs - (_changeMs - StayDownMs)) / 1000.0:0.0} s");
            down = false;
            _changeMs = nowMs + BetweenCollapsesMs;
        }
        else if (nowMs >= _changeMs)
        {
            if (down) log($"Bot '{name}': nobody revived it in time");
            down = !down;
            _changeMs = nowMs + (down ? StayDownMs : BetweenCollapsesMs);
        }
        _revived = false;
        return down;
    }
}
