# SPDX-License-Identifier: Apache-2.0
"""What the resources of others call and Scarlett does not offer, and why.

The lists of functions come from the program itself (docs/compat/functions-*.txt: a test of each repository keeps them right).
functions-idle-*.txt has the ones that answer, so that the script goes on, and do nothing. They do not count as offered, and each one says why.
Resources are only read: nothing of theirs is copied, and nothing of theirs runs here.

  python matrix.py --resources <folder> [--resources <folder>] [--api natives-named.json] [--bench bench.json] [--story ESX.json] [--out matrix.md] [--check]

--bench adds what happened when each one ran, written by interop_resources.ps1 of ScarlettLauncher. --story, the same of a whole framework, written by frameworks.ps1:
its file has the name of its folder.
--check fails when a resource did not start or complained of something that is not in "known" of reasons.json, when a function that is missing has no reason in reasons.json, when a reason is there for one that is offered, or when
the part of the API that is covered goes below the "minimum" of reasons.json.
"""
import argparse, collections, fnmatch, json, pathlib, re, sys

HERE = pathlib.Path(__file__).resolve().parent
ROOT = HERE.parent.parent
SKIP = {"node_modules", ".git", "tests", "test"}

def read(path): return path.read_text(encoding="utf-8", errors="replace")
def names(path): return {l.strip() for l in read(path).splitlines() if l.strip()}
def with_why(path): return dict(l.strip().split(": ", 1) for l in read(path).splitlines() if l.strip())

def bare(code):
    """Lua without its comments, and with its texts empty."""
    code = re.sub(r"--\[(=*)\[.*?\]\1\]|--[^\n]*", "", code, flags=re.S)
    code = re.sub(r"\[(=*)\[.*?\]\1\]", '""', code, flags=re.S)
    return re.sub(r"'(?:\\.|[^'\\\n])*'|\"(?:\\.|[^\"\\\n])*\"", '""', code)

LINE = re.compile(r"\b(client_scripts?|server_scripts?|shared_scripts?|files?)\b\s*\(?\s*(\{.*?\}|'[^']*'|\"[^\"]*\")", re.S)

def scripts(folder, manifest, others):
    """The files that the manifest names, each with its side. What is not in it never runs. "lent" is a file of another resource: only the names that it makes count here."""
    text = re.sub(r"--\[\[.*?\]\]|--[^\n]*", "", read(manifest), flags=re.S)
    files = [p for p in folder.rglob("*") if p.is_file() and not SKIP & {x.lower() for x in p.relative_to(folder).parts[:-1]}]
    for kind, value in LINE.findall(text):
        side = "shared" if kind.startswith("file") else kind.split("_")[0]  # what a library loads later with require, in any side
        for pattern in re.findall(r"'([^']*)'|\"([^\"]*)\"", value):
            pattern = (pattern[0] or pattern[1]).replace("\\", "/").lstrip("./")
            if pattern.startswith("@"):
                name, _, file = pattern[1:].partition("/")
                if name.lower() in others and (others[name.lower()] / file).is_file(): yield "lent", others[name.lower()] / file
                continue
            if not pattern.endswith((".lua", "*")): continue
            glob = pattern.replace("**/", "*").replace("**", "*")
            for p in files:
                name = p.relative_to(folder).as_posix()
                if p.suffix == ".lua" and (name == pattern or fnmatch.fnmatch(name, glob)): yield side, p

def unloaded(folder, manifest):
    """What it brings that is not a script, and that nobody loads here."""
    text = re.sub(r"--\[\[.*?\]\]|--[^\n]*", "", read(manifest), flags=re.S)
    out = []
    if re.search(r"^\s*(map|this_is_a_map|data_file)\b", text, re.M): out.append("su mapa o sus archivos de datos")
    if any(p.is_file() and p.suffix.lower() not in (".md", ".txt") for p in (folder / "stream").rglob("*")): out.append("sus modelos (`stream/`)")
    return out

CALL = re.compile(r"(?<![\w.:])((?:Citizen\.)?[A-Z]\w+)\s*\(")

def calls(files):
    """side -> name -> whether it always looks first if the function is there."""
    code = collections.defaultdict(str)
    for side, path in files: code[side] += "\n" + bare(read(path))
    own = set()
    for text in code.values():
        own |= set(re.findall(r"\bfunction\s+([A-Z]\w+)\s*\(", text)) | set(re.findall(r"\blocal\s+(?:function\s+)?([A-Z]\w+)", text))
        own |= set(re.findall(r"^\s*([A-Z]\w+)\s*=", text, re.M))
        for arguments in re.findall(r"\bfunction\b[^()\n]*\(([^()]*)\)", text): own |= set(re.findall(r"\b[A-Z]\w+\b", arguments))
    every = "\n".join(code.values())
    out = {}
    code.pop("lent", None)
    for side, text in code.items():
        out[side] = {}
        for name in set(CALL.findall(text)) - own:
            asks = re.search(r"\b(?:type|pcall)\s*\(\s*(?:rawget\(_G,\s*)?%s\b(?!\s*\()|\b(?:if|and|or|not)\s+%s\b(?!\s*[(.:\[])|=\s*%s\s*(?:or|and|$)" % ((re.escape(name),) * 3), every, re.M)
            out[side][name] = asks is not None
    return out

KINDS = {"page": "Página personal del cliente de VI-MP, sin scripts: se abre, pero nadie le envía los datos que espera (`vimp:state`)", "theme": "Tema de colores del cliente de VI-MP, sin scripts: el servidor no lo usa"}

def bench(path, known, wrong):
    """(folder, resource) -> what happened with it, alone and together with the others."""
    out = {}
    for o in json.loads(read(path)):
        folder, _, together = o["Set"].partition(" ")
        notes = [KINDS[o["Kind"]]] if o["Kind"] in KINDS else []
        good = o["Server"] and o["Client"] is not False and (o["Entered"] or o["Refusal"])
        if not good: wrong.append(f"{o['Set']}/{o['Name']} did not start: server={o['Server']} client={o['Client']} entered={o['Entered']}")
        if o["Refusal"] and not together: notes.append("Hace su trabajo: no deja entrar a quien no está en su lista")
        for p in o["Problems"]:
            why = next((k["why"] for k in known if k["resource"] == p["Resource"] and k["text"] in p["Text"]), None)
            if why is None: wrong.append(f"{o['Set']}/{o['Name']}: {p['Side']} [{p['Resource']}] {p['Text'][:200]}")
            notes.append(why or f"SIN MOTIVO: {p['Text'][:120]}")
        had = out.setdefault((folder, o["Name"]), [True, []])
        had[0] &= bool(good)
        had[1] += [n for n in dict.fromkeys(notes) if n not in had[1]]
    return out

def story(path, known, wrong):
    """The same as bench() of a framework that ran whole, and the steps of its story."""
    o, folder = json.loads(read(path)), path.stem
    out = {(folder, n.lower()): [True, []] for n in o["Resources"]}
    for p in o["Problems"]:
        who = re.match(r"\[script:([^\]]+)\]|(\S+)", p["Text"])
        who = who and (who[1] or who[2])
        why = next((k["why"] for k in known if k["resource"] == who and k["text"] in p["Text"]), None)
        if why is None: wrong.append(f"{folder}: {p['Side']} {p['Text'][:200]}")
        if (folder, str(who).lower()) in out: out[(folder, str(who).lower())][1].append(why or f"SIN MOTIVO: {p['Text'][:120]}")
    for s in o["Steps"]:
        if not s["Ok"]: wrong.append(f"{folder}: the story stops at '{s['Name']}': {s['Detail'][:200]}")
    return out, o["Steps"]

def together(found):
    """[(name, why)] -> one sentence for each reason, the longest list first."""
    by = collections.defaultdict(list)
    for name, why in found: by[why].append(name)
    return " ".join(f"{', '.join(sorted(n))}: {w[0].lower() + w[1:] if w[:2] != w[:2].upper() else w}" for w, n in sorted(by.items(), key=lambda x: (-len(x[1]), x[0])))

def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("--resources", action="append", default=[], type=pathlib.Path)
    p.add_argument("--api", type=pathlib.Path, help="the list of functions that VI-MP publishes")
    p.add_argument("--client", type=pathlib.Path, default=ROOT.parent / "ScarlettLauncher" / "docs" / "compat" / "functions-client.txt")
    p.add_argument("--bench", type=pathlib.Path)
    p.add_argument("--story", action="append", default=[], type=pathlib.Path)
    p.add_argument("--out", type=pathlib.Path)
    p.add_argument("--check", action="store_true")
    a = p.parse_args()

    offered = {"server": names(ROOT / "docs" / "compat" / "functions-server.txt"), "client": names(a.client)}
    idle = {side: with_why((ROOT / "docs" / "compat" if side == "server" else a.client.parent) / f"functions-idle-{side}.txt") for side in ("server", "client")}
    book = json.loads(read(HERE / "reasons.json"))
    why, wrong = {}, []
    if names(ROOT / "docs" / "compat" / "functions-client.txt") != offered["client"]: wrong.append("docs/compat/functions-client.txt is not the one of ScarlettLauncher: copy it")
    if with_why(ROOT / "docs" / "compat" / "functions-idle-client.txt") != idle["client"]: wrong.append("docs/compat/functions-idle-client.txt is not the one of ScarlettLauncher: copy it")
    told = {w for side in idle.values() for w in side.values()}
    wrong += [f"the reason of a function that does nothing is not in 'idle' of reasons.json: {w}" for w in sorted(told - set(book["idle"]))]
    wrong += [f"'idle' of reasons.json has a reason that no function has: {w}" for w in sorted(set(book["idle"]) - told)]
    wrong += [f"{n} ({side}) is offered and also in the list of what does nothing" for side in idle for n in sorted(set(idle[side]) & offered[side])]
    for reason in book["reasons"]:
        for side in reason["sides"]:
            for name in reason["names"]:
                why[(side, name)] = reason["why"]
                if name in offered[side]: wrong.append(f"{name} ({side}) is offered and reasons.json says why it is not")

    ran = bench(a.bench, book["known"], wrong) if a.bench else {}
    if a.bench and not ran: wrong.append("the bench is empty")
    stories = {}
    for path in a.story:
        more, stories[path.stem] = story(path, book["known"], wrong)
        ran.update(more)
    lines, lacking, silent = [], collections.defaultdict(set), collections.defaultdict(set)
    if stories:
        lines += ["## El recorrido de rol", "", "Con un servidor de verdad y dos clientes de verdad, sobre un juego inventado. **No se ha visto en GTA VI.**", "",
                  "| Paso | " + " | ".join(stories) + " |", "|---|" + "---|" * len(stories)]
        for step in dict.fromkeys(s["Name"] for steps in stories.values() for s in steps):
            if step not in book["steps"]: wrong.append(f"'{step}' is a step without its text in 'steps' of reasons.json")
            cells = [next((("Sí" if s["Ok"] else "No") for s in steps if s["Name"] == step), "-") for steps in stories.values()]
            lines.append(f"| {book['steps'].get(step, step)} | {' | '.join(cells)} |")
        lines.append("")
    if a.resources:
        lines += ["## Por recurso", "", "Leído de los scripts que nombra cada manifiesto, sin ejecutarlos. \"Lo comprueba\" quiere decir que el recurso mira antes si la función existe y sigue sin ella.", "",
                  "\"En el banco\" es lo que pasó al arrancarlo con un servidor y un cliente reales, solo y con los demás de su carpeta, sobre un juego de mentira." if ran else "", "",
                  "\"No hace nada\" son las que responden para que el recurso siga, pero sin efecto en el juego. El registro lo avisa la primera vez que un recurso llama a una.", ""]
        for root in a.resources:
            seen = {m.parent: m for m in [*root.rglob("__resource.lua"), *root.rglob("fxmanifest.lua")]}
            others = {m.name.lower(): m for m in seen}
            lines += [f"### {root.name}", "", "| Recurso | En el banco | Usa | No está | No hace nada |", "|---|---|---|---|---|"]
            for folder in sorted({*seen, *(pathlib.Path(root) / n for r, n in ran if r == root.name and n.lower() not in others)}, key=lambda x: x.name.lower()):
                used = calls(scripts(folder, seen[folder], others)) if folder in seen else {}
                started = ran.get((root.name, folder.name)) or ran.get((root.name, folder.name.lower()))
                if ran and started is None: wrong.append(f"{root.name}/{folder.name} was not in the bench")
                result = "-" if started is None else ("Arranca" if started[0] else "No arranca") + (". " + ". ".join(started[1]) if started[1] else "")
                total, missing, nothing = set(), {}, {}
                for side, found in used.items():
                    for name, asks in found.items():
                        total.add(name)
                        sides = ["client", "server"] if side == "shared" else [side]
                        if any(name in offered[s] for s in sides): continue
                        quiet = next((idle[s][name] for s in sides if name in idle[s]), None)
                        if quiet is not None:
                            nothing[name] = book["idle"].get(quiet, "SIN MOTIVO")
                            silent[name].add(folder.name)
                            continue
                        missing[name] = (sides[0], asks)
                        lacking[(sides[0], name)].add(folder.name)
                files = unloaded(folder, seen[folder]) if folder in seen else []
                cell = together([(f"`{n}`" + (" (lo comprueba)" if missing[n][1] else ""), why.get((missing[n][0], n), "SIN MOTIVO")) for n in missing])
                if files: cell = (cell + " " + " y ".join(files).capitalize() + ": Scarlett no carga archivos de mapa ni modelos propios.").strip()
                lines.append(f"| {folder.name} | {result} | {len(total)} | {cell or 'Nada'} | {together([(f'`{n}`', w) for n, w in nothing.items()]) or 'Ninguna'} |")
            lines.append("")
        lines.append("")
    if a.api:
        api = json.loads(read(a.api))["cfx"]
        count = {"server": [0, 0], "client": [0, 0]}
        for f in api:
            for side in (["client", "server"] if f["side"] == "shared" else [f["side"]]):
                for name in [f["name"], *f.get("aliases", [])]:
                    count[side][1] += 1
                    if name in offered[side]: count[side][0] += 1
                    else: lacking[(side, name)].add("API")
        lines += ["## Funciones de VI-MP", ""]
        for side, (have, total) in count.items():
            part = have * 100 // total
            lines.append(f"- {'Servidor' if side == 'server' else 'Cliente'}: {have} de {total} ({part} %).")
            if part < book["minimum"][side]: wrong.append(f"the {side} covers {part} % and the minimum is {book['minimum'][side]} %")
        lines.append("")
    lines += ["## Lo que no está y por qué", "", "| Función | Lado | Quién la usa | Por qué |", "|---|---|---|---|"]
    for (side, name), who in sorted(lacking.items(), key=lambda x: (x[0][1], x[0][0])):
        reason = why.get((side, name))
        if reason is None: wrong.append(f"{name} ({side}) is missing without a reason: {', '.join(sorted(who))}")
        users = ", ".join(sorted(who - {"API"})) or "Ningún recurso leído"
        lines.append(f"| `{name}` | {'Servidor' if side == 'server' else 'Cliente'} | {users} | {reason or 'SIN MOTIVO'} |")
    if silent:
        lines += ["", "## Lo que responde y no hace nada, por número de recursos", "", "| Función | Recursos | Quién la usa |", "|---|---|---|"]
        lines += [f"| `{n}` | {len(w)} | {', '.join(sorted(w))} |" for n, w in sorted(silent.items(), key=lambda x: (-len(x[1]), x[0]))]
    head = ["# Matriz de compatibilidad", "", f"Generada por `tools/compat/matrix.py`. El servidor ofrece {len(offered['server'])} funciones y el cliente {len(offered['client'])}. Otras {len(idle['server'])} y {len(idle['client'])} responden sin hacer nada.", ""]
    text = "\n".join(head + lines) + "\n"
    if a.out: a.out.write_text(text, encoding="utf-8", newline="\n")
    else: sys.stdout.reconfigure(encoding="utf-8"); print(text)
    for w in wrong: print("!!", w, file=sys.stderr)
    print(f"{len(lacking)} missing, {len(silent)} that do nothing, {len(wrong)} problems", file=sys.stderr)
    return 1 if a.check and wrong else 0

if __name__ == "__main__": sys.exit(main())
