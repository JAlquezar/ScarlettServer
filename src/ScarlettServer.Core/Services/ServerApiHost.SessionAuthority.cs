using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services;

/// <summary>Sessions created by /api/join, offered to the UDP relay as its only source of truth.</summary>
public sealed partial class ServerApiHost : ISnet2SessionAuthority
{
    public static readonly TimeSpan SessionLifetime = TimeSpan.FromMinutes(30);
    private const string BotIdPrefix = "scarlett-bot-";

    private string OpenSession(PlayerRecord rec, string ip, byte[] sessionPublicKey, bool provenIdentity)
    {
        string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        if (provenIdentity)
        {
            // Same identity, newer join: the previous session of this player ends here.
            foreach (var kv in _sessions)
                if (kv.Value.PlayerId.Equals(rec.PlayerId, StringComparison.OrdinalIgnoreCase) && _sessions.TryRemove(kv.Key, out _))
                    _kickedTokens[kv.Key] = new(SessionEnd.Elsewhere, I18n.T("str.kick.elsewhere"), "", DateTimeOffset.UtcNow);
        }
        string name = NameHere(rec);
        _sessions[token] = new ActiveSession
        {
            SessionToken = token,
            PlayerId = rec.PlayerId,
            Username = name,
            Ip = ip,
            Grant = new Snet2SessionGrant(token, rec.PlayerId, name, sessionPublicKey),
        };
        StateChanged?.Invoke();
        return token;
    }

    /// <summary>Their name, or the one that they have while they are here: see <see cref="PlayerNames"/>.</summary>
    private string NameHere(PlayerRecord rec)
    {
        IEnumerable<string> inside = _config.UniqueNames
            ? _sessions.Values.Where(s => !s.PlayerId.Equals(rec.PlayerId, StringComparison.OrdinalIgnoreCase) && !IsExpired(s)).Select(s => s.Username) : [];
        string name = PlayerNames.For(rec.Username, _config.BlockedNameWords, inside);
        if (name != rec.Username) EmitLog("INFO", "join", I18n.F("str.log.other_name_fmt", rec.Username, rec.PlayerId, name));
        return name;
    }

    bool ISnet2SessionAuthority.TryFindByReference(ReadOnlySpan<byte> reference32, [NotNullWhen(true)] out Snet2SessionGrant? grant)
    {
        grant = null;
        foreach (ActiveSession s in _sessions.Values)
        {
            if (s.Grant is null || !CryptographicOperations.FixedTimeEquals(s.Grant.Reference, reference32)) continue;
            if (IsExpired(s)) return false;
            grant = s.Grant;
            return true;
        }
        return false;
    }

    bool ISnet2SessionAuthority.TryFindByToken(string token, [NotNullWhen(true)] out Snet2SessionGrant? grant)
    {
        grant = _sessions.TryGetValue(token, out ActiveSession? s) && !IsExpired(s) ? s.Grant : null;
        return grant is not null;
    }

    bool ISnet2SessionAuthority.IsActive(string token, bool touch)
    {
        if (!_sessions.TryGetValue(token, out ActiveSession? s) || IsExpired(s)) return false;
        if (touch) s.LastSeenUtc = DateTimeOffset.UtcNow;
        return true;
    }

    private static bool IsExpired(ActiveSession s) => DateTimeOffset.UtcNow - s.LastSeenUtc > SessionLifetime;

    private void ApplyRelayPolicy()
    {
        ApplyScripts();
        if (UdpRelay is null) return;
        UdpRelay.AllowLegacyText = _config.AllowLegacyTextProtocol;
        (UdpRelay.WebPort, UdpRelay.PassageOn) = (_config.InfoPort, _config.OnePort);
        EntityAuthorityOption.TryParse(_config.EntityAuthority, out EntityAuthorityMode entities);
        UdpRelay.SetEntityAuthority(entities);
        UdpRelay.Cipher = CipherOption.Parse(_config.Cipher);
        UdpRelay.Batching = _config.NetBatching;
        UdpRelay.Saving = _config.NetSaving;
        WorldLog.Enabled = _config.WorldLog;
        UdpRelay.Entities.Journal = _config.WorldLog ? _journal : null;
        UdpRelay.SetRates(new Net.SyncRates(_config.SyncHzFoot, _config.SyncHzCars, _config.SyncHzTraffic));
        UdpRelay.Entities.SetTrafficLimit(_config.TrafficLimit);
        UdpRelay.Entities.AllowCarTheft = _config.CarTheft;
        UdpRelay.Entities.SetKeepCars(_config.KeepCarsMinutes);
        UdpRelay.Entities.ShareAlone = _world?.StreetWatched ?? false;
        UdpRelay.SetFullSync(_config.FullSync, FullSyncParts.Off(_config.FullSyncWithout));
        UdpRelay.Recording = AntiCheatOption.IsRecording(_config.AntiCheat);
    }

    /// <summary>Ids travel inside '|' separated messages and one length byte, and bots own a prefix.</summary>
    private static bool IsAcceptablePlayerId(string id) =>
        id.Length > 0 && Encoding.UTF8.GetByteCount(id) <= Snet2Wire.MaxPlayerIdBytes
        && !id.Any(c => c == '|' || char.IsControl(c))
        && !id.StartsWith(BotIdPrefix, StringComparison.OrdinalIgnoreCase);

    private static string CleanUsername(string name)
    {
        string clean = SanitizePipeField(PlayerNames.Visible(name));
        if (clean.Length > PlayerNames.MostLetters) clean = clean[..PlayerNames.MostLetters];
        bool reserved = clean.Equals("[Server]", StringComparison.OrdinalIgnoreCase) || clean.Equals("[Admin]", StringComparison.OrdinalIgnoreCase);
        return clean.Length == 0 || reserved ? "Player" : clean;
    }
}
