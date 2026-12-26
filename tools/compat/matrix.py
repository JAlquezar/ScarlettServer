# SPDX-License-Identifier: Apache-2.0
"""What the resources of others call and Scarlett does not offer, and why.

The two lists of functions come from the program itself (docs/compat/functions-*.txt: a test of each repository keeps them right).
Resources are only read: nothing of theirs is copied, and nothing of theirs runs here.

  python matrix.py --resources <folder> [--resources <folder>] [--api natives-named.json] [--out matrix.md] [--check]

--check fails when a function that is missing has no reason in reasons.json, when a reason is there for one that is offered, or when
the part of the API that is covered goes below the "minimum" of reasons.json.
"""
import argparse, collections, fnmatch, json, pathlib, re, sys

HERE = pathlib.Path(__file__).resolve().parent
ROOT = HERE.parent.parent
SKIP = {"node_modules", ".git", "tests", "test"}

def read(path): return path.read_text(encoding="utf-8", errors="replace")
def names(path): return {l.strip() for l in read(path).splitlines() if l.strip()}

def bare(code):
    """Lua without its comments, and with its texts empty."""
    code = re.sub(r"--\[(=*)\[.*?\]\1\]|--[^\n]*", "", code, flags=re.S)
    code = re.sub(r"\[(=*)\[.*?\]\1\]", '""', code, flags=re.S)
    return re.sub(r"'(?:\\.|[^'\\\n])*'|\"(?:\\.|[^\"\\\n])*\"", '""', code)

LINE = re.compile(r"\b(client_scripts?|server_scripts?|shared_scripts?)\b\s*\(?\s*(\{.*?\}|'[^']*'|\"[^\"]*\")", re.S)

def scripts(folder, manifest):
    """The files that the manifest names, each with its side. What is not in it never runs."""
    text = re.sub(r"--\[\[.*?\]\]|--[^\n]*", "", read(manifest), flags=re.S)
    files = [p for p in folder.rglob("*") if p.is_file() and not SKIP & {x.lower() for x in p.relative_to(folder).parts[:-1]}]
    for kind, value in LINE.findall(text):
        side = kind.split("_")[0]
        for pattern in re.findall(r"'([^']*)'|\"([^\"]*)\"", value):
            pattern = (pattern[0] or pattern[1]).replace("\\", "/").lstrip("./")
            if pattern.startswith("@") or not pattern.endswith((".lua", "*")): continue
            glob = pattern.replace("**/", "*").replace("**", "*")
            for p in files:
                name = p.relative_to(folder).as_posix()
                if p.suffix == ".lua" and (name == pattern or fnmatch.fnmatch(name, glob)): yield side, p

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
    for side, text in code.items():
        out[side] = {}
        for name in set(CALL.findall(text)) - own:
            asks = re.search(r"\b(?:type|pcall)\s*\(\s*(?:rawget\(_G,\s*)?%s\b(?!\s*\()|\b(?:if|and|or|not)\s+%s\b(?!\s*[(.\w])|=\s*%s\s*(?:or|and|$)" % ((re.escape(name),) * 3), every, re.M)
            out[side][name] = asks is not None
    return out

def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("--resources", action="append", default=[], type=pathlib.Path)
    p.add_argument("--api", type=pathlib.Path, help="the list of functions that VI-MP publishes")
    p.add_argument("--client", type=pathlib.Path, default=ROOT.parent / "ScarlettLauncher" / "docs" / "compat" / "functions-client.txt")
    p.add_argument("--out", type=pathlib.Path)
    p.add_argument("--check", action="store_true")
    a = p.parse_args()

    offered = {"server": names(ROOT / "docs" / "compat" / "functions-server.txt"), "client": names(a.client)}
    book = json.loads(read(HERE / "reasons.json"))
    why, wrong = {}, []
    for reason in book["reasons"]:
        for side in reason["sides"]:
            for name in reason["names"]:
                why[(side, name)] = reason["why"]
                if name in offered[side]: wrong.append(f"{name} ({side}) is offered and reasons.json says why it is not")

    lines, lacking = [], collections.defaultdict(set)
    if a.resources:
        lines += ["## Por recurso", "", "Leído de los scripts que nombra cada manifiesto, sin ejecutarlos. \"Lo comprueba\" quiere decir que el recurso mira antes si la función existe y sigue sin ella.", "",
                  "| Recurso | Funciones que usa | No están | Por qué |", "|---|---|---|---|"]
        for root in a.resources:
            for manifest in sorted([*root.rglob("fxmanifest.lua"), *root.rglob("__resource.lua")]):
                folder = manifest.parent
                used = calls(scripts(folder, manifest))
                total, missing = set(), {}
                for side, found in used.items():
                    for name, asks in found.items():
                        total.add(name)
                        sides = ["client", "server"] if side == "shared" else [side]
                        if any(name in offered[s] for s in sides): continue
                        missing[name] = (sides[0], asks)
                        lacking[(sides[0], name)].add(folder.name)
                cell = ", ".join(f"`{n}`" + (" (lo comprueba)" if missing[n][1] else "") for n in sorted(missing)) or "Ninguna"
                reason = " ".join(dict.fromkeys(why.get((missing[n][0], n), "SIN MOTIVO") for n in sorted(missing)))
                lines.append(f"| {folder.name} | {len(total)} | {cell} | {reason or '-'} |")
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
    head = ["# Matriz de compatibilidad", "", f"Generada por `tools/compat/matrix.py`. El servidor ofrece {len(offered['server'])} funciones y el cliente {len(offered['client'])}.", ""]
    text = "\n".join(head + lines) + "\n"
    if a.out: a.out.write_text(text, encoding="utf-8", newline="\n")
    else: sys.stdout.reconfigure(encoding="utf-8"); print(text)
    for w in wrong: print("!!", w, file=sys.stderr)
    print(f"{len(lacking)} missing, {len(wrong)} problems", file=sys.stderr)
    return 1 if a.check and wrong else 0

if __name__ == "__main__": sys.exit(main())
