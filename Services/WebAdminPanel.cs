namespace ScarlettServer.Services;

/// <summary>
/// Self-contained dark Scarlett HTML5 remote Web Admin panel served on /admin (authenticates via X-Admin-Key).
/// Zero external CDN or NuGet dependencies.
/// </summary>
public static class WebAdminPanel
{
    public static string RenderHtml() => """
<!DOCTYPE html>
<html lang="en">
<head>
  <meta charset="UTF-8" />
  <meta name="viewport" content="width=device-width, initial-scale=1.0" />
  <title>Scarlett Server Host — Remote Web Admin</title>
  <link rel="icon" type="image/svg+xml" href="data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 64 64'%3E%3Cdefs%3E%3ClinearGradient id='g' x1='0' y1='0' x2='1' y2='1'%3E%3Cstop offset='0' stop-color='%23e23b4e'/%3E%3Cstop offset='1' stop-color='%238f1f2c'/%3E%3C/linearGradient%3E%3C/defs%3E%3Crect x='2' y='2' width='60' height='60' rx='10' fill='url(%23g)'/%3E%3Ctext x='32' y='43' text-anchor='middle' font-family='Segoe UI,Arial,sans-serif' font-weight='700' font-size='30' fill='%23ffffff'%3ESH%3C/text%3E%3C/svg%3E" />
  <style>
    :root {
      --bg:#0b0d12; --panel:rgba(18,22,32,.86); --panel2:#1c222e; --stroke:#262e3d;
      --text:#f0f3f8; --muted:#8c96a9; --scarlet:#e23b4e; --scarlet2:#f35063; --ok:#3fbf7f; --warn:#f0b429;
    }
    * { box-sizing:border-box; }
    body {
      margin:0; font-family:"Segoe UI Variable Text","Segoe UI",system-ui,sans-serif; color:var(--text);
      background:
        radial-gradient(45% 45% at 88% 8%, rgba(226,59,78,.18), transparent 70%),
        radial-gradient(35% 45% at 12% 92%, rgba(82,181,232,.11), transparent 70%),
        var(--bg);
      min-height:100vh;
    }
    .wrap { max-width:1120px; margin:0 auto; padding:26px 18px 56px; }
    .hero, .card {
      background:var(--panel); border:1px solid var(--stroke); border-radius:14px;
      padding:18px; backdrop-filter:blur(10px);
    }
    .hero {
      display:flex; flex-wrap:wrap; justify-content:space-between; align-items:center; gap:14px;
      border-color:rgba(226,59,78,.48); margin-bottom:14px; box-shadow:0 16px 40px rgba(0,0,0,.45);
    }
    .brand { display:flex; align-items:center; gap:12px; }
    .dot { width:10px; height:10px; border-radius:50%; background:var(--muted); }
    .dot.ok { background:var(--ok); box-shadow:0 0 12px rgba(63,191,127,.8); }
    h1 { margin:0; font-size:21px; letter-spacing:.03em; } h1 span { color:var(--scarlet); }
    h2 { margin:0 0 12px; font-size:11.5px; color:var(--muted); text-transform:uppercase; letter-spacing:.14em; }
    .kpis { display:grid; grid-template-columns:repeat(4,minmax(160px,1fr)); gap:12px; margin-bottom:14px; }
    .kpi { background:var(--panel); border:1px solid var(--stroke); border-radius:14px; padding:14px 16px; }
    .kpi .k { font-size:10.5px; color:var(--muted); text-transform:uppercase; letter-spacing:.14em; font-weight:700; }
    .kpi .v { font-size:22px; font-weight:800; margin-top:6px; }
    .kpi .s { font-size:11.5px; color:var(--muted); margin-top:2px; }
    .grid { display:grid; grid-template-columns:repeat(auto-fit,minmax(320px,1fr)); gap:14px; }
    input, select, button {
      font-family:inherit; font-size:13px; border-radius:9px; border:1px solid var(--stroke);
      background:#090b10; color:var(--text); padding:8px 11px; outline:none;
    }
    input:focus, select:focus { border-color:var(--scarlet); }
    button { cursor:pointer; background:var(--panel2); font-weight:600; transition:background .15s, border-color .15s; }
    button:hover { background:#262e3e; border-color:#3b465c; }
    button.accent { background:linear-gradient(135deg,var(--scarlet2),var(--scarlet)); border:0; color:#fff; }
    button.accent:hover { filter:brightness(1.08); }
    .row { display:flex; gap:8px; flex-wrap:wrap; align-items:center; margin-bottom:10px; }
    .player {
      display:flex; justify-content:space-between; align-items:center;
      padding:9px 12px; background:var(--panel2); border:1px solid var(--stroke); border-radius:10px; margin-bottom:7px;
    }
    .muted { color:var(--muted); font-size:12px; }
    @media (max-width:760px) { .kpis { grid-template-columns:repeat(2,1fr); } }
  </style>
</head>
<body>
  <div class="wrap">
    <div class="hero">
      <div class="brand">
        <span class="dot" id="srvDot"></span>
        <div>
          <h1><span>SCARLETT</span> COMMAND WEB ADMIN</h1>
          <div class="muted" id="srvMeta">Disconnected · Enter your X-Admin-Key</div>
        </div>
      </div>
      <div class="row" style="margin:0">
        <input id="apiKey" type="password" placeholder="X-Admin-Key" style="width:220px" />
        <button class="accent" onclick="connect()">Connect</button>
      </div>
    </div>

    <div class="kpis">
      <div class="kpi"><div class="k">Players</div><div class="v" id="stOnline">—</div><div class="s" id="stUnique">Unique: —</div></div>
      <div class="kpi"><div class="k">World Sync</div><div class="v" id="stWorld">—</div><div class="s">Weather &amp; Clock</div></div>
      <div class="kpi"><div class="k">Security</div><div class="v" id="stBans">—</div><div class="s" id="stQueue">Queue: —</div></div>
      <div class="kpi"><div class="k">3D Test Bot</div><div class="v" id="stBot">OFF</div><div class="s" id="stBotSub">Idle</div></div>
    </div>

    <div class="grid">
      <div class="card">
        <h2>Broadcast &amp; Operations</h2>
        <div class="row">
          <input id="annMsg" placeholder="Global announcement..." style="flex:1" />
          <button class="accent" onclick="sendAnnounce()">Send</button>
        </div>
        <div class="row">
          <button onclick="reloadResources()">Hot-Reload Resources</button>
          <button onclick="createBackup()">Create Data Backup</button>
          <button id="btnBot" class="accent" onclick="toggleBot()">Spawn 3D Bot</button>
          <button onclick="refreshAll()">Refresh</button>
        </div>
        <div class="muted" id="actionLog">Ready.</div>
      </div>

      <div class="card">
        <h2>World Sync (Weather &amp; Clock)</h2>
        <div class="row">
          <select id="wWeather">
            <option value="clear">Clear</option><option value="clouds">Clouds</option>
            <option value="rain">Rain</option><option value="thunder">Thunder</option>
            <option value="fog">Fog</option><option value="sunset">Sunset</option>
          </select>
          <input id="wHour" type="number" min="0" max="23" value="12" style="width:72px" />
          <input id="wMin" type="number" min="0" max="59" value="0" style="width:72px" />
          <button class="accent" onclick="applyWorld()">Apply</button>
        </div>
        <div class="row">
          <label class="muted">Traffic</label><input id="wTraffic" type="number" min="0" max="1.5" step="0.1" value="1.0" style="width:72px" />
          <label class="muted">Peds</label><input id="wPeds" type="number" min="0" max="1.5" step="0.1" value="1.0" style="width:72px" />
          <label class="muted"><input id="wCops" type="checkbox" checked /> Random Cops</label>
          <label class="muted"><input id="wSharedAmb" type="checkbox" checked /> Shared Traffic/Peds</label>
          <label class="muted"><input id="wVoice" type="checkbox" checked /> Voice 3D</label>
          <label class="muted"><input id="wCreator" type="checkbox" checked /> Initial Creator</label>
        </div>
        <h2>Online Players</h2>
        <div id="playersBox" class="muted">No active sessions.</div>
      </div>
    </div>
  </div>
  <script>
    const keyInput = document.getElementById("apiKey");
    keyInput.value = sessionStorage.getItem("scarlett_admin_key") || "";
    function headers() {
      const k = keyInput.value.trim();
      sessionStorage.setItem("scarlett_admin_key", k);
      return { "Content-Type": "application/json", "X-Admin-Key": k };
    }
    async function api(path, method = "GET", body = null) {
      const res = await fetch(path, { method, headers: headers(), body: body ? JSON.stringify(body) : undefined });
      const data = await res.json();
      if (!res.ok) throw new Error(data.message || ("HTTP " + res.status));
      return data;
    }
    async function refreshAll() {
      try {
        const st = await api("/api/admin/status");
        document.getElementById("srvDot").classList.add("ok");
        document.getElementById("srvMeta").textContent = `${st.serverName} (${st.serverId}) · Connected`;
        document.getElementById("stOnline").textContent = `${st.playersOnline}/${st.maxPlayers}`;
        document.getElementById("stUnique").textContent = `Unique: ${st.uniquePlayers}`;
        document.getElementById("stBans").textContent = `${st.activeBans} bans`;
        document.getElementById("stQueue").textContent = `Queue: ${st.queueLength}`;
        document.getElementById("stBot").textContent = st.botRunning ? "ACTIVE" : "OFF";
        document.getElementById("stBotSub").textContent = st.botRunning ? `${st.botPacketsSent} pkt -> ${st.botFollowing || "origin"}` : "Idle";
        document.getElementById("btnBot").textContent = st.botRunning ? "Stop 3D Bot" : "Spawn 3D Bot";
        const w = await (await fetch("/api/world/state")).json();
        document.getElementById("stWorld").textContent = `${w.weather.toUpperCase()} ${String(w.gameHour).padStart(2,"0")}:${String(w.gameMinute).padStart(2,"0")}`;
        if (typeof w.trafficDensity === "number") document.getElementById("wTraffic").value = w.trafficDensity.toFixed(1);
        if (typeof w.pedDensity === "number") document.getElementById("wPeds").value = w.pedDensity.toFixed(1);
        if (typeof w.randomCops === "boolean") document.getElementById("wCops").checked = w.randomCops;
        if (typeof w.sharedAmbient === "boolean") document.getElementById("wSharedAmb").checked = w.sharedAmbient;
        if (typeof w.voiceEnabled === "boolean") document.getElementById("wVoice").checked = w.voiceEnabled;
        const mutedSet = new Set((st.mutedVoice || []).map(x => String(x).toLowerCase()));
        const box = document.getElementById("playersBox");
        if (!st.sessions || st.sessions.length === 0) { box.innerHTML = '<span class="muted">No active sessions.</span>'; return; }
        box.innerHTML = st.sessions.map(s => {
          const isMuted = mutedSet.has(String(s.playerId).toLowerCase());
          return `
          <div class="player">
            <div><strong>${s.username}</strong> <span class="muted">${s.ip}${isMuted ? ' · MUTED' : ''}</span></div>
            <div>
              <button onclick="openCreator('${s.playerId}')">Creator</button>
              <button onclick="toggleMute('${s.playerId}',${!isMuted})">${isMuted ? 'Unmute' : 'Mute'}</button>
              <button onclick="kick('${s.playerId}')">Kick</button>
              <button class="accent" onclick="ban('${s.playerId}','${s.username}')">Ban</button>
            </div>
          </div>`;
        }).join("");
      } catch (e) { document.getElementById("actionLog").textContent = e.message; }
    }
    function connect() { refreshAll(); }
    async function sendAnnounce() {
      const text = document.getElementById("annMsg").value.trim();
      if (!text) return;
      await api("/api/admin/announce", "POST", { text });
      document.getElementById("annMsg").value = "";
      document.getElementById("actionLog").textContent = "Announcement sent.";
    }
    async function kick(id) { await api("/api/admin/kick", "POST", { playerId: id, reason: "Kicked via Web Admin" }); refreshAll(); }
    async function ban(id, name) { await api("/api/admin/ban", "POST", { playerId: id, username: name, reason: "Banned via Web Admin" }); refreshAll(); }
    async function openCreator(id) { await api("/api/admin/creator", "POST", { playerId: id, resetCompleted: true }); document.getElementById("actionLog").textContent = "Opened creator studio for player."; }
    async function toggleMute(id, muted) { await api("/api/admin/mute", "POST", { playerId: id, muted }); refreshAll(); }
    async function reloadResources() { const r = await api("/api/admin/resources/reload", "POST", {}); document.getElementById("actionLog").textContent = `Resources reloaded: ${r.count}`; }
    async function createBackup() { const r = await api("/api/admin/backup", "POST", { note: "WebAdmin" }); document.getElementById("actionLog").textContent = `Backup created: ${r.fileName}`; }
    async function toggleBot() { const r = await api("/api/admin/bot", "POST", { action: "toggle" }); document.getElementById("actionLog").textContent = r.running ? `3D Bot active (${r.botName})` : "3D Bot stopped."; refreshAll(); }
    async function applyWorld() {
      await api("/api/admin/world", "POST", {
        weather: document.getElementById("wWeather").value,
        gameHour: +document.getElementById("wHour").value,
        gameMinute: +document.getElementById("wMin").value,
        trafficDensity: +document.getElementById("wTraffic").value,
        pedDensity: +document.getElementById("wPeds").value,
        randomCops: document.getElementById("wCops").checked,
        sharedAmbient: document.getElementById("wSharedAmb").checked,
        voiceEnabled: document.getElementById("wVoice").checked,
        requireCreator: document.getElementById("wCreator").checked
      });
      refreshAll();
    }
    if (keyInput.value) refreshAll();
  </script>
</body>
</html>
""";
}
