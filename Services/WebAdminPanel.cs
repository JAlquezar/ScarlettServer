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
  <style>
    :root { --bg:#0e1014; --panel:#161a21; --panel2:#1e242d; --stroke:#2a313c; --text:#e8ebf0; --muted:#8a94a6; --scarlet:#e23b4e; --ok:#3fbf7f; }
    * { box-sizing:border-box; }
    body { margin:0; font-family:"Segoe UI",system-ui,sans-serif; background:radial-gradient(circle at top right,#29131c 0%,var(--bg) 52%); color:var(--text); }
    .wrap { max-width:1040px; margin:0 auto; padding:24px 16px 48px; }
    .bar, .card { background:var(--panel); border:1px solid var(--stroke); border-radius:12px; padding:16px; margin-bottom:14px; }
    .bar { display:flex; flex-wrap:wrap; justify-content:space-between; align-items:center; gap:12px; border-color:rgba(226,59,78,0.45); }
    h1 { margin:0; font-size:20px; } h1 span { color:var(--scarlet); }
    h2 { margin:0 0 10px; font-size:14px; color:var(--muted); text-transform:uppercase; letter-spacing:0.05em; }
    .grid { display:grid; grid-template-columns:repeat(auto-fit,minmax(300px,1fr)); gap:14px; }
    input, select, button { font-family:inherit; font-size:13px; border-radius:8px; border:1px solid var(--stroke); background:#0b0d11; color:var(--text); padding:8px 10px; }
    button { cursor:pointer; background:var(--panel2); font-weight:600; }
    button:hover { background:#27303d; }
    button.accent { background:var(--scarlet); border-color:var(--scarlet); color:#fff; }
    .row { display:flex; gap:8px; flex-wrap:wrap; align-items:center; margin-bottom:8px; }
    .pill { display:inline-block; padding:4px 10px; border-radius:999px; background:var(--panel2); border:1px solid var(--stroke); font-size:12px; margin-right:6px; }
    .player { display:flex; justify-content:space-between; align-items:center; padding:8px 10px; background:var(--panel2); border-radius:8px; margin-bottom:6px; }
    .muted { color:var(--muted); font-size:12px; }
  </style>
</head>
<body>
  <div class="wrap">
    <div class="bar">
      <div>
        <h1><span>SCARLETT</span> WEB ADMIN</h1>
        <div class="muted" id="srvMeta">Disconnected · Enter your X-Admin-Key</div>
      </div>
      <div class="row" style="margin:0">
        <input id="apiKey" type="password" placeholder="X-Admin-Key" style="width:220px" />
        <button class="accent" onclick="connect()">Connect</button>
      </div>
    </div>

    <div id="statsRow" style="margin-bottom:14px">
      <span class="pill" id="stOnline">Online: —</span>
      <span class="pill" id="stUnique">Unique: —</span>
      <span class="pill" id="stBans">Bans: —</span>
      <span class="pill" id="stQueue">Queue: —</span>
      <span class="pill" id="stWorld">World: —</span>
      <span class="pill" id="stBot">Bot: Off</span>
    </div>

    <div class="grid">
      <div class="card">
        <h2>Broadcast & Quick Actions</h2>
        <div class="row">
          <input id="annMsg" placeholder="Global announcement..." style="flex:1" />
          <button class="accent" onclick="sendAnnounce()">Send</button>
        </div>
        <div class="row">
          <button onclick="reloadResources()">Hot-Reload Resources</button>
          <button onclick="createBackup()">Create Data Backup</button>
          <button id="btnBot" class="accent" onclick="toggleBot()">Spawn 3D Bot</button>
          <button onclick="refreshAll()">Refresh Now</button>
        </div>
        <div class="muted" id="actionLog">Ready.</div>
      </div>

      <div class="card">
        <h2>World Sync (Weather & Clock)</h2>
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
        document.getElementById("srvMeta").textContent = `${st.serverName} (${st.serverId}) · Connected`;
        document.getElementById("stOnline").textContent = `Online: ${st.playersOnline}/${st.maxPlayers}`;
        document.getElementById("stUnique").textContent = `Unique: ${st.uniquePlayers}`;
        document.getElementById("stBans").textContent = `Bans: ${st.activeBans}`;
        document.getElementById("stQueue").textContent = `Queue: ${st.queueLength}`;
        document.getElementById("stBot").textContent = st.botRunning ? `Bot: ON (${st.botPacketsSent} pkt -> ${st.botFollowing || "origin"})` : "Bot: Off";
        document.getElementById("btnBot").textContent = st.botRunning ? "Stop 3D Bot" : "Spawn 3D Bot";
        const w = await (await fetch("/api/world/state")).json();
        document.getElementById("stWorld").textContent = `World: ${w.weather} ${String(w.gameHour).padStart(2,"0")}:${String(w.gameMinute).padStart(2,"0")}`;
        const box = document.getElementById("playersBox");
        if (!st.sessions || st.sessions.length === 0) { box.innerHTML = '<span class="muted">No active sessions.</span>'; return; }
        box.innerHTML = st.sessions.map(s => `
          <div class="player">
            <div><strong>${s.username}</strong> <span class="muted">${s.ip}</span></div>
            <div>
              <button onclick="kick('${s.playerId}')">Kick</button>
              <button class="accent" onclick="ban('${s.playerId}','${s.username}')">Ban</button>
            </div>
          </div>`).join("");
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
    async function reloadResources() { const r = await api("/api/admin/resources/reload", "POST", {}); document.getElementById("actionLog").textContent = `Resources reloaded: ${r.count}`; }
    async function createBackup() { const r = await api("/api/admin/backup", "POST", { note: "WebAdmin" }); document.getElementById("actionLog").textContent = `Backup created: ${r.fileName}`; }
    async function toggleBot() { const r = await api("/api/admin/bot", "POST", { action: "toggle" }); document.getElementById("actionLog").textContent = r.running ? `3D Bot active (${r.botName})` : "3D Bot stopped."; refreshAll(); }
    async function applyWorld() {
      await api("/api/admin/world", "POST", { weather: document.getElementById("wWeather").value, gameHour: +document.getElementById("wHour").value, gameMinute: +document.getElementById("wMin").value });
      refreshAll();
    }
    if (keyInput.value) refreshAll();
  </script>
</body>
</html>
""";
}
