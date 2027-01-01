// SPDX-License-Identifier: Apache-2.0
// What a script in JavaScript finds: events, exports, timers, state bags and the page. The names follow FiveM so that its resources are
// recognised. The rest of the library is written once, in Lua, and reaches here through the machine next door. The code is our own.
// Each text stays under 16 KB, the most that MSVC takes in one literal.
#pragma once

namespace scarlett
{
constexpr const char* kJsPreludeBase = R"JS((core) => {
"use strict";
const G = globalThis, { host, invoke, find, pack, timer, fail, server } = core;
const LOG = 1, EMIT = 2, EMIT_NET = 3, LISTEN = 4, CALL_EXPORT = 5, CALL_REF = 6, RESOLVE = 7, BAG_GET = 11, BAG_SET = 12, LUA = 100;
const MISSING = 0, DONE = 1, WAITING = 2, FAILED = 3;
const define = (name, value) => Object.defineProperty(G, name, { value, writable: true, enumerable: false, configurable: true });
const wanted = (fn, name) => { if (typeof fn !== "function") throw new TypeError(`${name}: a function is missing`); return fn; };
core.define = define; core.wanted = wanted;
core.error = (text) => new Error(text);
define("global", G);
G.source = "";

// ---------------------------------------------------------------- the console

const seen = (value) => {
    if (typeof value === "string") return value;
    if (value instanceof Error) return core.describe(value);
    if (typeof value === "function") return `[function ${value.name || "without a name"}]`;
    if (typeof value !== "object" || value === null) return String(value);
    const open = [];
    try {
        return JSON.stringify(value, function (_, v) {
            if (typeof v === "bigint") return String(v);
            if (typeof v === "function") return `[function ${v.name}]`;
            if (typeof v !== "object" || v === null) return v;
            while (open.length && open[open.length - 1] !== this) open.pop();
            if (open.includes(v)) return "[again]";
            open.push(v);
            return v instanceof Map ? Object.fromEntries(v) : v instanceof Set ? [...v] : v;
        }) ?? String(value);
    } catch { return Object.prototype.toString.call(value); }
};
const say = (level) => (...values) => { host(LOG, level, values.map(seen).join(" ")); };
define("console", { log: say(0), info: say(0), debug: say(0), trace: say(0), dir: say(0), warn: say(1), error: say(2), assert: (ok, ...values) => { if (!ok) say(2)("assertion failed", ...values); } });

// ---------------------------------------------------------------- basic

define("IsDuplicityVersion", () => server);
define("GetGameTimer", core.now);
define("GetCurrentResourceName", () => core.name);

// Another file of the same resource, that runs once. The path begins where the file that asks is.
const modules = new Map();
const requireFrom = (folder) => (what) => {
    what = String(what);
    const lacks = (why) => new Error(`require('${what}') needs Node.js, and there is none here${why}. Put the script and what it uses in one file`);
    if (what === "ws" && server) return G.WebSocket;
    if (!/^\.{0,2}\//.test(what)) throw lacks("");
    const path = [];
    for (const step of `${what[0] === "/" ? "" : folder}/${what}`.split("/")) {
        if (step === ".." && !path.length) throw lacks(": it is out of the resource");
        if (step === "..") path.pop(); else if (step !== "" && step !== ".") path.push(step);
    }
    const name = ["", ".js", ".cjs", ".json", "/index.js"].map((end) => path.join("/") + end).find((file) => modules.has(file) || G.LoadResourceFile(core.name, file) != null);
    if (name === undefined) throw new Error(`require('${what}'): there is no such file in the resource`);
    if (modules.has(name)) return modules.get(name).exports;
    const code = G.LoadResourceFile(core.name, name), module = { id: name, filename: name, exports: {} };
    if (name.endsWith(".json")) module.exports = JSON.parse(code);
    else {
        if (/^\s*(?:import\b[^(]*?["']|export\s*[{*]|export\s+(?:default|const|let|class|function|async)\b)/m.test(code)) throw lacks(": that file is one of its modules");
        const at = name.includes("/") ? name.slice(0, name.lastIndexOf("/")) : "";
        modules.set(name, module);
        try { new Function("module", "exports", "require", "__filename", "__dirname", code).call(module.exports, module, module.exports, requireFrom(at), name, at); }
        catch (e) { modules.delete(name); throw e; }
    }
    modules.set(name, module);
    return module.exports;
};
define("require", requireFrom(""));

// A vector is a list, as in FiveM, that also has x, y, z and w.
const parts = ["x", "y", "z", "w"];
const vectors = [2, 3, 4, 4].map((count) => {
    const kind = Object.create(Array.prototype);
    for (let i = 0; i < count; i++) Object.defineProperty(kind, parts[i], { get() { return this[i]; }, set(v) { this[i] = v; }, configurable: true });
    return kind;
});
core.vectors(vectors);
["vector2", "vector3", "vector4", "quat"].forEach((name, kind) => define(name, (...v) => {
    const from = typeof v[0] === "object" && v[0] !== null ? (Array.isArray(v[0]) ? v[0] : parts.map((p) => v[0][p])) : v;
    return Object.setPrototypeOf(Array.from({ length: Math.min(kind + 2, 4) }, (_, i) => Number(from[i] ?? 0)), vectors[kind]);
}));

// ---------------------------------------------------------------- time

class Timeout {
    constructor(id) { this.id = id; }
    ref() { return this; }
    unref() { return this; }
    hasRef() { return true; }
    [Symbol.toPrimitive]() { return this.id; }
}
const ONCE = 0, AGAIN = 1, TICK = 2;
const later = (kind, name) => (fn, ms, ...args) => new Timeout(timer(kind, Number(ms) || 0, wanted(fn, name), args));
const stop = (id) => { if (id) core.clear(Number(id)); };
define("setTimeout", later(ONCE, "setTimeout"));
define("setInterval", later(AGAIN, "setInterval"));
define("setImmediate", (fn, ...args) => G.setTimeout(fn, 0, ...args));
define("requestAnimationFrame", (fn) => timer(ONCE, 0, wanted(fn, "requestAnimationFrame"), []));
for (const name of ["clearTimeout", "clearInterval", "clearImmediate", "clearTick", "cancelAnimationFrame"]) define(name, stop);
// Every turn. One that is still waiting for something is not called again until it ends.
define("setTick", (fn) => {
    wanted(fn, "setTick");
    let busy = false;
    return timer(TICK, 0, () => {
        if (busy) return;
        const r = fn();
        if (!r || typeof r.then !== "function") return;
        busy = true;
        r.then(() => { busy = false; }, (e) => { busy = false; fail("setTick", e); });
    }, []);
});
define("Wait", (ms) => new Promise((go) => { timer(ONCE, Number(ms) || 0, go, []); }));

// ---------------------------------------------------------------- calls between resources

const tickets = new Map(), early = new Map(), offered = new Map();
const flat = (values) => values.length === 0 ? undefined : values.length === 1 ? values[0] : values;
const gave = ([state, value], what, ticket) => {
    if (state === DONE) return flat(value);
    if (state === FAILED) throw new Error(value);
    if (state === MISSING) throw new Error(`there is no ${what} (its resource may not be running)`);
    return new Promise((ok, no) => { tickets.set(value ?? ticket, { ok, no }); });
};
core.gave = gave;
core.enter[4] = (ticket, ok, value) => {
    const waits = tickets.get(ticket);
    if (!waits) return [];
    tickets.delete(ticket);
    if (ok) waits.ok(flat(value)); else waits.no(new Error(String(value)));
    return [];
};

// Runs a function for somebody else. If it gives a promise, the result travels later with RESOLVE.
const answer = (fn, args, ticket) => {
    let r;
    try {
        r = fn(...args);
        if (!r || typeof r.then !== "function") return [DONE, pack(true, [r])];
    } catch (e) { return [FAILED, core.describe(e)]; }
    early.set(ticket, null);
    const tell = (ok, value) => { if (early.has(ticket)) early.set(ticket, [ok ? DONE : FAILED, value]); else host(RESOLVE, ticket, ok, value); };
    r.then((v) => {
        let packed;
        try { packed = pack(true, [v]); } catch (e) { return tell(false, core.describe(e)); }
        tell(true, packed);
    }, (e) => tell(false, core.describe(e)));
    return [WAITING];
};
// After the promises that were ready: one that is already settled does not make anybody wait.
core.settled = (ticket) => { const r = early.get(ticket); early.delete(ticket); return r ?? [WAITING]; };
core.enter[2] = (name, args, ticket) => offered.has(name) ? answer(offered.get(name), args, ticket) : [MISSING];
core.enter[3] = (number, args, ticket) => { const fn = core.functionOf(number); return fn ? answer(fn, args, ticket) : [MISSING]; };
// A function that lives in another machine. `keep` tells its owner when nobody uses it any more.
core.proxy = (keep, instance, number) => (...args) => { void keep; return gave(host(CALL_REF, instance, number, pack(true, args)), "function of another resource"); };

const DATABASES = new Set(["oxmysql", "mysql-async", "ghmattimysql"]), WAITS = /^(query|single|scalar|insert|update|prepare|rawExecute|transaction|execute|fetch)$/;
// Some libraries do not say exports('name', fn): they answer the event that FiveM asks with, also in the name of another resource.
const lent = new Map();
let watching = false;
const ask = (resource, name) => {
    const key = `${resource}\n${name}`;
    if (!lent.has(key)) {
        G.emit(`__cfx_export_${resource}_${name}`, (fn) => { lent.set(key, fn); });
        if (lent.has(key) && !watching) { watching = true; G.on("onResourceStop", () => { lent.clear(); }); }
    }
    return lent.get(key);
};
const others = new Map();
const other = (resource) => {
    if (!others.has(resource)) others.set(resource, new Proxy({}, {
        get: (_, name) => typeof name !== "string" ? undefined : (...args) => {
            // The database: without a function to call, what it finds comes in a promise.
            const export_ = DATABASES.has(resource) && WAITS.test(name) && !args.some((a) => typeof a === "function") ? `${name}_async` : name;
            const found = host(CALL_EXPORT, resource, export_, pack(true, args)), answers = found[0] === MISSING && ask(resource, name);
            return answers ? answers(...args) : gave(found, `export '${name}' in resource '${resource}'`);
        },
        set: () => { throw new Error("an export is offered with exports('name', function)"); },
    }));
    return others.get(resource);
};
define("exports", new Proxy(() => {}, {
    get: (_, resource) => typeof resource === "string" ? other(resource) : undefined,
    set: () => { throw new Error("an export is offered with exports('name', function)"); },
    apply: (_, __, [name, fn]) => { offered.set(String(name), wanted(fn, `exports('${String(name)}')`)); },
}));
})JS";

constexpr const char* kJsPreludeWorld = R"JS((core) => {
"use strict";
const G = globalThis, { host, invoke, find, pack, fail, server, define, wanted } = core;
const EMIT = 2, EMIT_NET = 3, LISTEN = 4, BAG_GET = 11, BAG_SET = 12, LUA = 100;

// ---------------------------------------------------------------- the library that is written in Lua, and the functions of the host

let bridge = 0;
const library = (name) => (...args) => { const ticket = --bridge; return core.gave(host(LUA, name, pack(true, args), ticket), name, ticket); };
const inLibrary = (name) => host(LUA, name, null, 0)[0] === 1;
const missing = new Set();
const lookFor = (name) => {
    if (missing.has(name)) { core.absent(name); return undefined; }
    let fn;
    if (inLibrary(name)) fn = library(name);
    else {
        const number = find(name);
        if (number === undefined) { missing.add(name); core.absent(name); return undefined; }
        fn = (...args) => invoke(number, ...args);
    }
    define(name, fn);
    return fn;
};
{
    const short = inLibrary("GetHashKey") ? library("GetHashKey") : core.hash, known = new Map();
    const hash = (text) => {
        text = String(text);
        let number = known.get(text);
        if (number === undefined) { number = short(text); if (known.size < 4096) known.set(text, number); }
        return number;
    };
    define("GetHashKey", hash);
    define("joaat", hash);
}

// ---------------------------------------------------------------- events

const events = new Map(), cards = new Map();
const eventOf = (name) => { let e = events.get(name); if (!e) events.set(name, e = { net: false, list: [] }); return e; };
const listen = (name, fn, net = false) => {
    name = String(name);
    const e = eventOf(name);
    e.list.push(wanted(fn, `on('${name}')`));
    if (net) e.net = true;
    if (e.list.length === 1) host(LISTEN, name, true);
};
const openToNet = (name, fn) => { eventOf(String(name)).net = true; if (fn) listen(name, fn); };
const forget = (name, fn) => {
    const e = events.get(String(name)), at = e ? e.list.indexOf(fn) : -1;
    if (at < 0) return;
    e.list.splice(at, 1);
    if (e.list.length === 0) host(LISTEN, String(name), false);
};
for (const name of ["on", "addEventListener", "AddEventHandler"]) define(name, listen);
for (const name of ["onNet", "addNetEventListener", "RegisterNetEvent", "RegisterServerEvent"]) define(name, openToNet);
for (const name of ["removeEventListener", "RemoveEventHandler"]) define(name, forget);

// Players at the door: what the handlers get besides the name cannot travel as data.
const door = (id, name) => {
    const tell = (what, value) => G.ScarlettDoor(id, what, value ?? null), text = (value) => value === undefined || value === null ? null : String(value);
    return [name, (reason) => { tell("reason", text(reason)); }, {
        defer: () => { tell("defer"); }, update: (message) => { tell("update", text(message)); },
        done: (reason) => { cards.delete(id); tell("done", text(reason)); },
        handover: (data) => { tell("handover", JSON.stringify(data)); },
        presentCard: (card, answered) => { cards.set(id, answered); tell("card", typeof card === "string" ? card : JSON.stringify(card)); },
    }];
};
core.enter[1] = (name, source, net, args) => {
    if (name === "#card") {
        const answered = cards.get(args[0]);
        G.source = source;
        if (answered) answered(JSON.parse(args[1]), args[1]);
        return [1];
    }
    const e = events.get(name);
    if (!e || e.list.length === 0) return [0];
    if (net && !e.net) return [-1];
    const before = G.source, now = e.list.slice();
    const given = server && !net && name === "playerConnecting" ? door(source, args[0]) : args;
    for (const fn of now) {
        G.source = source;
        try { fn(...given); } catch (x) { fail(`event '${name}'`, x); }
    }
    G.source = before;
    return [now.length];
};
const emit = (name, ...args) => host(EMIT, String(name), pack(true, args))[0];
define("emit", emit);
define("TriggerEvent", emit);
if (server) {
    const emitNet = (name, target, ...args) => {
        const to = Number(target ?? NaN);
        if (!Number.isInteger(to)) throw new TypeError(`emitNet('${name}'): the player is missing, or -1 for everybody`);
        host(EMIT_NET, String(name), to, pack(false, args));
    };
    define("emitNet", emitNet);
    define("TriggerClientEvent", emitNet);
    define("TriggerLatentClientEvent", (name, target, _, ...args) => emitNet(name, target, ...args));
    define("getPlayers", () => Array.from({ length: G.GetNumPlayerIndices() }, (_, i) => G.GetPlayerFromIndex(i)));
    define("getPlayerIdentifiers", (player) => Array.from({ length: G.GetNumPlayerIdentifiers(player) }, (_, i) => G.GetPlayerIdentifier(player, i)));
} else {
    const emitNet = (name, ...args) => { host(EMIT_NET, String(name), 0, pack(false, args)); };
    define("emitNet", emitNet);
    define("TriggerServerEvent", emitNet);
    define("TriggerLatentServerEvent", (name, _, ...args) => emitNet(name, ...args));
}

// ---------------------------------------------------------------- state bags

// What the server writes reaches everybody. What a client writes stays here unless it asks for it with set().
const bag = (name) => new Proxy({}, {
    get: (_, key) => key === "set" ? (k, value, replicated) => { host(BAG_SET, name, String(k), value, replicated === true); }
        : typeof key === "string" ? host(BAG_GET, name, key)[0] : undefined,
    set: (_, key, value) => { host(BAG_SET, name, String(key), value, server); return true; },
});
const holder = (name) => ({ get state() { return bag(name()); } });
define("NewStateBag", (name) => bag(String(name)));
define("GlobalState", bag("global"));
// "private" is what only that player receives, and that only the server writes.
define("Player", (number) => {
    const of = () => !server && Number(number) === -1 ? G.GetPlayerServerId(G.PlayerId()) : Number(number);
    return { get state() { return bag(`player:${of()}`); }, get private() { return bag(`private:${of()}`); } };
});
define("Entity", (handle) => holder(() => G.GetStateBagNameForEntity(handle)));
if (!server) define("LocalPlayer", G.Player(-1));

// ---------------------------------------------------------------- a line that stays open, only in the server

// As the one of the browsers, and with on() as the one that the scripts of Node.js use.
if (server) {
    const STATES = { CONNECTING: 0, OPEN: 1, CLOSING: 2, CLOSED: 3 };
    class WebSocket {
        #heard = new Map();
        #line;
        constructor(url, protocols, options) {
            if (protocols && typeof protocols === "object" && !Array.isArray(protocols)) [protocols, options] = [[], protocols];
            this.url = String(url);
            this.readyState = 0;
            this.protocol = "";
            const tell = (type, event, ...plain) => {
                this[`on${type}`]?.({ type, target: this, ...event });
                for (const [fn, bare] of [...(this.#heard.get(type) ?? [])]) bare ? fn(...plain) : fn({ type, target: this, ...event });
            };
            this.#line = library("ConnectWebSocket")(this.url, {
                protocols: [protocols ?? []].flat().map(String), headers: options?.headers ?? {},
                open: (line) => { this.readyState = 1; this.protocol = line?.protocol ?? ""; tell("open", {}); },
                message: (_, data, binary) => tell("message", { data }, data, binary),
                close: (_, code, reason) => {
                    this.readyState = 3;
                    if (code === 1006) tell("error", { message: reason }, new Error(reason || "the connection was lost"));
                    tell("close", { code, reason, wasClean: code !== 1006 }, code, reason);
                },
            });
        }
        #hear(type, fn, bare) { if (!this.#heard.has(type)) this.#heard.set(type, new Map()); this.#heard.get(type).set(wanted(fn, "on"), bare); return this; }
        on(type, fn) { return this.#hear(type, fn, true); }
        once(type, fn) { const one = (...a) => { this.#heard.get(type).delete(one); fn(...a); }; return this.#hear(type, one, true); }
        off(type, fn) { this.#heard.get(type)?.delete(fn); return this; }
        addEventListener(type, fn) { this.#hear(type, fn, false); }
        removeEventListener(type, fn) { this.off(type, fn); }
        send(data) {
            if (this.readyState === 0) throw new Error("WebSocket: it is not open yet");
            this.#line.send(typeof data === "string" || ArrayBuffer.isView(data) ? data : String(data), typeof data !== "string" && ArrayBuffer.isView(data));
        }
        close(code, reason) { if (this.readyState < 2) { this.readyState = 2; this.#line.close(code, reason); } }
        terminate() { this.close(); }
    }
    Object.assign(WebSocket, STATES, { WebSocket });
    Object.assign(WebSocket.prototype, STATES);
    define("WebSocket", WebSocket);
}

// ---------------------------------------------------------------- the page of the resource

if (!server) {
    const answers = new Map(), HEADS = { "Content-Type": "application/json; charset=utf-8" };
    define("SendNUIMessage", (message) => G.SendNuiMessage(JSON.stringify(message)));
    for (const name of ["RegisterNuiCallback", "RegisterNUICallback"]) define(name, (type, fn) => { answers.set(String(type), wanted(fn, name)); });
    // The oldest way: the call arrives as an event of this name.
    define("RegisterNuiCallbackType", (type) => { if (!answers.has(type)) answers.set(type, (data, reply) => { emit(`__cfx_nui:${type}`, data, reply); }); });
    core.enter[7] = (name, path, method, headers, body, ticket) => {
        const fn = answers.get(path) ?? answers.get(name);
        if (!fn) return [false];
        let done = false, data = {};
        const reply = (status, value) => {
            if (done) return;
            done = true;
            G.ScarlettAnswerPage(ticket, status, HEADS, JSON.stringify(value) ?? "null");
        };
        const failed = (e) => { reply(500, null); fail(`page '${name}'`, e); };
        if (body !== "") try { data = JSON.parse(body) ?? {}; } catch { /* it is not JSON: the script gets nothing */ }
        try {
            const r = fn(data, (value) => reply(200, value));
            if (r && typeof r.then === "function") r.then(undefined, failed);
        } catch (e) { failed(e); }
        return [true];
    };
}

// ---------------------------------------------------------------- everything else is looked for the first time that somebody says its name

Object.setPrototypeOf(G, new Proxy(Object.getPrototypeOf(G), {
    get: (all, name, self) => typeof name !== "string" || name in all ? Reflect.get(all, name, self) : lookFor(name),
    has: (all, name) => name in all || (typeof name === "string" && lookFor(name) !== undefined),
}));
})JS";
} // namespace scarlett
