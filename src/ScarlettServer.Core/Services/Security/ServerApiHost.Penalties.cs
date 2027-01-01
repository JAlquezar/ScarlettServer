using ScarlettServer.Services.Scripting;
using ScarlettServer.Services.Security;

namespace ScarlettServer.Services;

public sealed partial class ServerApiHost
{
    /// <summary>Somebody did it enough times. It comes from the thread of the network, that is not the one that throws anybody out.</summary>
    private void OnSuspicious(AntiCheatRecord record)
    {
        if (record.Again < AntiCheatRecorder.TimesToAct || AntiCheatPenalty.Read(_config.AntiCheatPenalties).FirstOrDefault(p => p.Rule == record.Rule) is not { } penalty) return;
        ThreadPool.QueueUserWorkItem(_ => Punish(record, penalty));
    }

    private void Punish(AntiCheatRecord record, AntiCheatPenalty penalty)
    {
        try
        {
            if (!IsPlayerOnline(record.PlayerId)) return;
            if (Ace.IsAllowed(ScriptWorld.PrincipalsOf(_world?.NumberOf(record.PlayerId) ?? 0, record.PlayerId, UdpRelay?.FindPlayer(record.PlayerId)?.Address, Access.GetRole(record.PlayerId)), "command.kick"))
            {
                EmitLog("INFO", "host", $"[anticheat] {record.PlayerId} may throw others out, so nothing is done: {penalty}");
                return;
            }
            string reason = I18n.F("str.anticheat.reason_fmt", I18n.T($"str.anticheat.rule.{record.Rule.ToString().ToLowerInvariant()}"));
            if (penalty.IsBan) BanPlayer(record.PlayerId, Players.GetById(record.PlayerId)?.Username, null, reason, penalty.Time, includeIp: false, actor: "AntiCheat");
            else KickPlayer(record.PlayerId, reason, "AntiCheat");
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException) { EmitLog("WARN", "host", $"[anticheat] {penalty} for {record.PlayerId} was not done: {ex.Message}"); }
    }
}
