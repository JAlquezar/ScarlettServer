namespace ScarlettServer.Services;

/// <summary>
/// Strict-CSP HTML5 remote Web Admin shell served on /admin (zero inline JS/CSS/data-URIs).
/// External same-origin assets: /admin/app.css, /admin/app.js, /admin/icon.svg.
/// </summary>
public static class WebAdminPanel
{
    public const string ContentSecurityPolicy =
        "default-src 'self'; base-uri 'none'; frame-ancestors 'none'; object-src 'none'; form-action 'self'";

    public static string RenderHtml() => """
<!DOCTYPE html>
<html lang="en">
<head>
  <meta charset="UTF-8" />
  <meta name="viewport" content="width=device-width, initial-scale=1.0" />
  <title>Scarlett Server Host — Remote Web Admin</title>
  <link rel="icon" type="image/svg+xml" href="/admin/icon.svg" />
  <link rel="stylesheet" href="/admin/app.css" />
  <script src="/admin/app.js" defer></script>
</head>
<body>
  <div class="wrap">
    <header class="hero">
      <div class="brand">
        <span class="dot" id="srvDot"></span>
        <div>
          <h1><span>SCARLETT</span> COMMAND WEB ADMIN</h1>
          <div class="muted" id="srvMeta">Disconnected · Enter your X-Admin-Key</div>
        </div>
      </div>
      <div class="row row-tight">
        <button id="btnModeToggle" type="button" title="Toggle Essentials / Advanced">Mode: Essentials</button>
        <input id="apiKey" type="password" placeholder="X-Admin-Key" class="w-key" />
        <button id="btnConnect" class="accent" type="button">Connect</button>
      </div>
    </header>

    <section class="kpis">
      <div class="kpi"><div class="k">Players</div><div class="v" id="stOnline">—</div><div class="s" id="stUnique">Unique: —</div></div>
      <div class="kpi"><div class="k">World Sync</div><div class="v" id="stWorld">—</div><div class="s">Weather &amp; Clock</div></div>
      <div class="kpi"><div class="k">Security &amp; AC v2</div><div class="v" id="stBans">—</div><div class="s" id="stQueue">Queue: —</div></div>
      <div class="kpi"><div class="k">Host Operations</div><div class="v" id="stBot">OFF</div><div class="s" id="stBotSub">Idle</div></div>
    </section>

    <div class="grid">
      <section class="card">
        <h2>Essentials · Broadcast &amp; Presets</h2>
        <div class="row">
          <input id="annMsg" placeholder="Global announcement..." class="flex-1" />
          <button id="btnAnnounce" class="accent" type="button">Send</button>
        </div>
        <div class="row">
          <label class="muted" for="presetSel">World Preset</label>
          <select id="presetSel">
            <option value="freeroam">Freeroam Standard</option>
            <option value="rp-starter">RP Starter (Rules + No RDM)</option>
            <option value="sandbox">Sandbox / Dev (0 Traffic)</option>
          </select>
          <button id="btnApplyPreset" type="button">Apply Preset</button>
        </div>
        <div class="row">
          <button id="btnReloadRes" type="button">Reload Resources</button>
          <button id="btnBackup" type="button">Backup Data</button>
          <button id="btnBot" class="accent" type="button">Spawn 3D Bot</button>
          <button id="btnRefresh" type="button">Refresh</button>
        </div>
        <div class="muted" id="actionLog">Ready.</div>
      </section>

      <section class="card">
        <h2>World Sync (Weather, Clock &amp; Rules)</h2>
        <div class="row">
          <select id="wWeather">
            <option value="clear">Clear</option><option value="clouds">Clouds</option>
            <option value="rain">Rain</option><option value="thunder">Thunder</option>
            <option value="fog">Fog</option><option value="sunset">Sunset</option>
            <option value="sunny">Sunny</option><option value="overcast">Overcast</option>
            <option value="drizzle">Drizzle</option><option value="hurricane">Hurricane</option>
            <option value="cycle">Changes by itself</option>
          </select>
          <input id="wHour" type="number" min="0" max="23" value="12" class="w-sm" />
          <input id="wMin" type="number" min="0" max="59" value="0" class="w-sm" />
          <button id="btnApplyWorld" class="accent" type="button">Apply</button>
        </div>
        <div class="row">
          <label class="muted">Traffic <input id="wTraffic" type="number" min="0" max="1.5" step="0.1" value="1.0" class="w-sm" /></label>
          <label class="muted">Peds <input id="wPeds" type="number" min="0" max="1.5" step="0.1" value="1.0" class="w-sm" /></label>
          <label class="muted"><input id="wCops" type="checkbox" checked /> Cops</label>
          <label class="muted"><input id="wSharedAmb" type="checkbox" checked /> AreaHost</label>
          <label class="muted"><input id="wVoice" type="checkbox" checked /> Voice 3D</label>
          <label class="muted"><input id="wCreator" type="checkbox" checked /> Creator</label>
        </div>
        <h2>Online Players</h2>
        <div id="playersBox" class="muted">No active sessions.</div>
      </section>

      <section class="card">
        <h2>RCON Console &amp; Resources</h2>
        <div class="row">
          <input id="rconCmd" placeholder="/help, /preset freeroam, /anticheat, /webhooks" class="flex-1" />
          <button id="btnRconRun" class="accent" type="button">Run</button>
        </div>
        <pre id="rconOut" class="console-box">Type a slash command and click Run.</pre>
        <h2>Modular Resources</h2>
        <div id="resourcesBox" class="muted">No resources loaded.</div>
      </section>

      <section class="card pro-only hidden" id="proOpsCard">
        <h2>Pro Ops · Anti-Cheat v2, Webhooks &amp; Staff</h2>
        <div class="muted" id="proMetrics">—</div>
        <h3>Staff Approvals &amp; Shifts</h3>
        <div id="staffBox" class="muted">No pending approvals.</div>
        <h3>Recent Logs</h3>
        <pre id="logsBox" class="console-box">Waiting for data...</pre>
      </section>
    </div>
  </div>
</body>
</html>
""";
}
