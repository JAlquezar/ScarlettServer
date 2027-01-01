namespace ScarlettServer.Services;

/// <summary>
/// Same-origin CSS, SVG icon, and CSP-safe DOM JavaScript for /admin (zero inline handlers or eval).
/// </summary>
public static class WebAdminAssets
{
    public static string RenderIconSvg() =>
        "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 64 64'>" +
        "<defs><linearGradient id='g' x1='0' y1='0' x2='1' y2='1'>" +
        "<stop offset='0' stop-color='#e23b4e'/><stop offset='1' stop-color='#8f1f2c'/></linearGradient></defs>" +
        "<rect x='2' y='2' width='60' height='60' rx='10' fill='url(#g)'/>" +
        "<text x='32' y='43' text-anchor='middle' font-family='Segoe UI,Arial,sans-serif' font-weight='700' font-size='30' fill='#ffffff'>S</text>" +
        "</svg>";

    public static string RenderCss() => """
:root {
  --bg:#0b0d12; --panel:rgba(18,22,32,.90); --panel2:#1c222e; --stroke:#262e3d;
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
.wrap { max-width:1180px; margin:0 auto; padding:24px 18px 56px; }
.hero, .card {
  background:var(--panel); border:1px solid var(--stroke); border-radius:14px;
  padding:18px; backdrop-filter:blur(10px);
}
.hero {
  display:flex; flex-wrap:wrap; justify-content:space-between; align-items:center; gap:14px;
  border-color:rgba(226,59,78,.48); margin-bottom:14px; box-shadow:0 16px 40px rgba(0,0,0,.45);
}
.brand { display:flex; align-items:center; gap:12px; }
.dot { width:10px; height:10px; border-radius:50%; background:var(--muted); display:inline-block; }
.dot.ok { background:var(--ok); box-shadow:0 0 12px rgba(63,191,127,.8); }
h1 { margin:0; font-size:20px; letter-spacing:.03em; } h1 span { color:var(--scarlet); }
h2 { margin:0 0 10px; font-size:11.5px; color:var(--muted); text-transform:uppercase; letter-spacing:.14em; }
h3 { margin:12px 0 8px; font-size:11px; color:var(--muted); text-transform:uppercase; letter-spacing:.12em; }
.kpis { display:grid; grid-template-columns:repeat(4,minmax(160px,1fr)); gap:12px; margin-bottom:14px; }
.kpi { background:var(--panel); border:1px solid var(--stroke); border-radius:14px; padding:14px 16px; }
.kpi .k { font-size:10.5px; color:var(--muted); text-transform:uppercase; letter-spacing:.14em; font-weight:700; }
.kpi .v { font-size:21px; font-weight:800; margin-top:6px; }
.kpi .s { font-size:11.5px; color:var(--muted); margin-top:2px; }
.grid { display:grid; grid-template-columns:repeat(auto-fit,minmax(340px,1fr)); gap:14px; }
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
.row-tight { margin-bottom:0; }
.flex-1 { flex:1; min-width:180px; }
.w-key { width:210px; }
.w-sm { width:72px; }
.player {
  display:flex; justify-content:space-between; align-items:center; gap:8px; flex-wrap:wrap;
  padding:9px 12px; background:var(--panel2); border:1px solid var(--stroke); border-radius:10px; margin-bottom:7px;
}
.actions { display:flex; gap:6px; flex-wrap:wrap; }
.console-box {
  background:#080a0f; border:1px solid var(--stroke); border-radius:9px; padding:10px;
  font-family:"Cascadia Code",Consolas,monospace; font-size:11.5px; color:#cbd5e1;
  max-height:170px; overflow:auto; white-space:pre-wrap; margin:0 0 10px;
}
.muted { color:var(--muted); font-size:12px; }
.hidden { display:none; }
@media (max-width:760px) { .kpis { grid-template-columns:repeat(2,1fr); } }
""";

    public static string RenderJs() => """
(() => {
  "use strict";
  const byId = (id) => document.getElementById(id);
  const keyInput = byId("apiKey");
  let essentialsOnly = true;
  keyInput.value = sessionStorage.getItem("scarlett_admin_key") || "";

  function headers() {
    const k = keyInput.value.trim();
    sessionStorage.setItem("scarlett_admin_key", k);
    return { "Content-Type": "application/json", "X-Admin-Key": k };
  }

  async function api(path, method = "GET", body = null) {
    const res = await fetch(path, {
      method,
      headers: headers(),
      body: body ? JSON.stringify(body) : undefined
    });
    const data = await res.json();
    if (!res.ok) throw new Error(data.message || ("HTTP " + res.status));
    return data;
  }

  function clearEl(el) {
    while (el.firstChild) el.removeChild(el.firstChild);
  }

  function makeBtn(label, accent, onClick) {
    const b = document.createElement("button");
    b.type = "button";
    b.textContent = label;
    if (accent) b.className = "accent";
    b.addEventListener("click", onClick);
    return b;
  }

  function renderPlayers(st) {
    const box = byId("playersBox");
    clearEl(box);
    const mutedSet = new Set((st.mutedVoice || []).map((x) => String(x).toLowerCase()));
    if (!st.sessions || st.sessions.length === 0) {
      const sp = document.createElement("span");
      sp.className = "muted";
      sp.textContent = "No active sessions.";
      box.appendChild(sp);
      return;
    }
    for (const s of st.sessions) {
      const row = document.createElement("div");
      row.className = "player";
      const left = document.createElement("div");
      const strong = document.createElement("strong");
      strong.textContent = s.username;
      const meta = document.createElement("span");
      meta.className = "muted";
      const isMuted = mutedSet.has(String(s.playerId).toLowerCase());
      meta.textContent = " " + s.ip + (isMuted ? " · MUTED" : "");
      left.appendChild(strong);
      left.appendChild(meta);

      const act = document.createElement("div");
      act.className = "actions";
      act.appendChild(makeBtn("Creator", false, async () => {
        await api("/api/admin/creator", "POST", { playerId: s.playerId, resetCompleted: true });
        byId("actionLog").textContent = "Opened creator studio for " + s.username;
      }));
      act.appendChild(makeBtn("Warn", false, async () => {
        await api("/api/admin/warn", "POST", { playerId: s.playerId, reason: "Moderator notice" });
        byId("actionLog").textContent = "Warned " + s.username;
      }));
      act.appendChild(makeBtn(isMuted ? "Unmute" : "Mute", false, async () => {
        await api("/api/admin/mute", "POST", { playerId: s.playerId, muted: !isMuted });
        await refreshAll();
      }));
      act.appendChild(makeBtn("Kick", false, async () => {
        await api("/api/admin/kick", "POST", { playerId: s.playerId, reason: "Kicked via Web Admin" });
        await refreshAll();
      }));
      act.appendChild(makeBtn("Ban", true, async () => {
        await api("/api/admin/ban", "POST", { playerId: s.playerId, username: s.username, reason: "Banned via Web Admin" });
        await refreshAll();
      }));
      row.appendChild(left);
      row.appendChild(act);
      box.appendChild(row);
    }
  }

  function renderResources(resources) {
    const box = byId("resourcesBox");
    clearEl(box);
    if (!resources || resources.length === 0) {
      box.textContent = "No resources discovered.";
      return;
    }
    for (const r of resources) {
      const row = document.createElement("div");
      row.className = "player";
      const left = document.createElement("div");
      const strong = document.createElement("strong");
      strong.textContent = r.name || r.id;
      const meta = document.createElement("span");
      meta.className = "muted";
      meta.textContent = " (" + r.id + " · " + (r.running ? "RUNNING" : "STOPPED") + ")";
      left.appendChild(strong);
      left.appendChild(meta);
      const act = document.createElement("div");
      act.className = "actions";
      act.appendChild(makeBtn(r.running ? "Stop" : "Start", !r.running, async () => {
        await api("/api/admin/resources/state", "POST", { id: r.id, running: !r.running });
        await refreshAll();
      }));
      row.appendChild(left);
      row.appendChild(act);
      box.appendChild(row);
    }
  }

  async function refreshProOps() {
    if (essentialsOnly) return;
    const [ac, wh, st, lg] = await Promise.all([
      api("/api/admin/anticheat"),
      api("/api/admin/webhooks"),
      api("/api/admin/staff/approvals"),
      api("/api/admin/logs")
    ]);
    byId("proMetrics").textContent =
      `AC ${ac.mode} checks=${ac.checks} viol=${ac.violations} | Webhooks pending=${wh.pending} ok=${wh.delivered} dead=${wh.deadLetter}`;
    const staffBox = byId("staffBox");
    clearEl(staffBox);
    const pending = (st.approvals || []).filter((a) => a.status === "pending");
    if (pending.length === 0) {
      staffBox.textContent = "No pending approvals.";
    } else {
      for (const a of pending) {
        const row = document.createElement("div");
        row.className = "player";
        const lbl = document.createElement("span");
        lbl.textContent = `${a.action} -> ${a.target} (by ${a.requestedBy})`;
        const act = document.createElement("div");
        act.className = "actions";
        act.appendChild(makeBtn("Approve", true, async () => {
          await api("/api/admin/staff/approvals", "POST", { action: "resolve", requestId: a.id, approve: true, reviewerId: "WebAdmin" });
          await refreshAll();
        }));
        act.appendChild(makeBtn("Reject", false, async () => {
          await api("/api/admin/staff/approvals", "POST", { action: "resolve", requestId: a.id, approve: false, reviewerId: "WebAdmin" });
          await refreshAll();
        }));
        row.appendChild(lbl);
        row.appendChild(act);
        staffBox.appendChild(row);
      }
    }
    byId("logsBox").textContent = (lg.lines || []).slice(-20).join("\n") || "No logs.";
  }

  async function refreshAll() {
    try {
      const st = await api("/api/admin/status");
      byId("srvDot").classList.add("ok");
      byId("srvMeta").textContent = `${st.serverName} (${st.serverId}) · Connected`;
      byId("stOnline").textContent = `${st.playersOnline}/${st.maxPlayers}`;
      byId("stUnique").textContent = `Unique: ${st.uniquePlayers}`;
      byId("stBans").textContent = `${st.activeBans} bans`;
      byId("stQueue").textContent = `Queue: ${st.queueLength}`;
      byId("stBot").textContent = st.botRunning ? "BOT ACTIVE" : "READY";
      byId("stBotSub").textContent = st.botRunning ? `${st.botPacketsSent} pkt -> ${st.botFollowing || "origin"}` : "Headless/Desktop OK";
      byId("btnBot").textContent = st.botRunning ? "Stop 3D Bot" : "Spawn 3D Bot";

      const [wRes, rRes] = await Promise.all([fetch("/api/world/state"), fetch("/api/resources")]);
      const w = await wRes.json();
      const resJson = await rRes.json();
      byId("stWorld").textContent = `${w.weather.toUpperCase()} ${String(w.gameHour).padStart(2, "0")}:${String(w.gameMinute).padStart(2, "0")}`;
      if (w.weatherSetting && document.activeElement !== byId("wWeather")) byId("wWeather").value = w.weatherSetting;
      if (typeof w.trafficDensity === "number") byId("wTraffic").value = w.trafficDensity.toFixed(1);
      if (typeof w.pedDensity === "number") byId("wPeds").value = w.pedDensity.toFixed(1);
      if (typeof w.randomCops === "boolean") byId("wCops").checked = w.randomCops;
      if (typeof w.sharedAmbient === "boolean") byId("wSharedAmb").checked = w.sharedAmbient;
      if (typeof w.voiceEnabled === "boolean") byId("wVoice").checked = w.voiceEnabled;
      renderPlayers(st);
      renderResources(resJson.resources || []);
      await refreshProOps();
    } catch (e) {
      byId("actionLog").textContent = e.message;
    }
  }

  byId("btnModeToggle").addEventListener("click", () => {
    essentialsOnly = !essentialsOnly;
    byId("btnModeToggle").textContent = essentialsOnly ? "Mode: Essentials" : "Mode: Pro Ops";
    byId("proOpsCard").classList.toggle("hidden", essentialsOnly);
    if (!essentialsOnly && keyInput.value) refreshProOps();
  });
  byId("btnConnect").addEventListener("click", refreshAll);
  byId("btnRefresh").addEventListener("click", refreshAll);
  byId("btnAnnounce").addEventListener("click", async () => {
    const text = byId("annMsg").value.trim();
    if (!text) return;
    await api("/api/admin/announce", "POST", { text });
    byId("annMsg").value = "";
    byId("actionLog").textContent = "Announcement sent.";
  });
  byId("btnApplyPreset").addEventListener("click", async () => {
    const preset = byId("presetSel").value;
    const r = await api("/api/admin/preset", "POST", { preset });
    byId("actionLog").textContent = `Applied preset: ${r.preset.name}`;
    await refreshAll();
  });
  byId("btnReloadRes").addEventListener("click", async () => {
    const r = await api("/api/admin/resources/reload", "POST", {});
    byId("actionLog").textContent = `Resources reloaded: ${r.count}`;
    await refreshAll();
  });
  byId("btnBackup").addEventListener("click", async () => {
    const r = await api("/api/admin/backup", "POST", { note: "WebAdmin" });
    byId("actionLog").textContent = `Backup created: ${r.fileName}`;
  });
  byId("btnBot").addEventListener("click", async () => {
    const r = await api("/api/admin/bot", "POST", { action: "toggle" });
    byId("actionLog").textContent = r.running ? `3D Bot active (${r.botName})` : "3D Bot stopped.";
    await refreshAll();
  });
  byId("btnApplyWorld").addEventListener("click", async () => {
    await api("/api/admin/world", "POST", {
      weather: byId("wWeather").value,
      gameHour: +byId("wHour").value,
      gameMinute: +byId("wMin").value,
      trafficDensity: +byId("wTraffic").value,
      pedDensity: +byId("wPeds").value,
      randomCops: byId("wCops").checked,
      sharedAmbient: byId("wSharedAmb").checked,
      voiceEnabled: byId("wVoice").checked,
      requireCreator: byId("wCreator").checked
    });
    await refreshAll();
  });
  byId("btnRconRun").addEventListener("click", async () => {
    const command = byId("rconCmd").value.trim();
    if (!command) return;
    const r = await api("/api/admin/rcon", "POST", { command });
    byId("rconOut").textContent = (r.output || []).join("\n") || (r.ok ? "OK" : "Failed");
  });
  if (keyInput.value) refreshAll();
})();
""";
}
