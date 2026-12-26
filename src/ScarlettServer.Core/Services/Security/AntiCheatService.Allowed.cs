namespace ScarlettServer.Services.Security;

/// <summary>What the server itself allows: who it moves, who it makes invincible.</summary>
public sealed partial class AntiCheatService
{
    public void RegisterServerTeleport(string playerId, double x, double y, double z, string reason = "server", DateTimeOffset? nowUtc = null)
    {
        if (string.IsNullOrWhiteSpace(playerId)) return;
        DateTimeOffset now = nowUtc ?? DateTimeOffset.UtcNow;
        lock (_gate)
        {
            PlayerAcState st = GetOrAddUnlocked(playerId);
            st.HasPendingSnapBack = true;
            st.SnapX = x;
            st.SnapY = y;
            st.SnapZ = z;
            st.SnapExpiresUtc = now.AddSeconds(Policy.SnapBackGraceSeconds);
            st.ExitGraceUntilUtc = now.AddSeconds(Policy.ExitVehicleGraceSeconds);
        }
    }

    /// <summary>For so many milliseconds this player may appear anywhere.</summary>
    public void AllowJumps(string playerId, int ms, DateTimeOffset? nowUtc = null)
    {
        lock (_gate)
        {
            PlayerAcState st = GetOrAddUnlocked(playerId);
            DateTimeOffset until = (nowUtc ?? DateTimeOffset.UtcNow).AddMilliseconds(ms);
            if (until > st.RespawnGraceUntilUtc) st.RespawnGraceUntilUtc = until;
        }
    }

    public void SetServerGodmode(string playerId, bool enabled)
    {
        if (string.IsNullOrWhiteSpace(playerId)) return;
        lock (_gate)
        {
            PlayerAcState st = GetOrAddUnlocked(playerId);
            st.ServerGodmode = enabled;
            if (enabled) st.AbsorbedHits = 0;
        }
    }
}
