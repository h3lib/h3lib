"""Makes docs/guide/index.html, the guide to the game's classes, from h3dump.json and the notes.

Usage: python tools/gen_guide.py metadata/h3dump.json [--notes folder] [--out file]
       (defaults: docs/guide/notes and docs/guide/index.html, next to this script's folder)

The page is one file that works offline. It has every class of the game's own code in full; a class
of Unity or another library is only there by name, if the game uses it, unless a note is about it.
H3Lib's names (wrappers, members, Listen...) are read from what gen_wrappers.py would write, so they
always agree with it. Notes for classes or members the dump doesn't have are printed as warnings.
"""

import argparse
import difflib
import glob
import json
import os
import re
import sys
from collections import defaultdict

import gen_wrappers

GAME_ASSEMBLIES = ("Footlong", "Assembly-CSharp", "BallisticTesting")
COMPILER_NAMESPACES = ("Microsoft.CodeAnalysis", "System.Runtime.CompilerServices", "Unity.Entities.CodeGeneratedRegistry")
SURE = ("tested", "clear", "guess")

# Member flags, the same numbers as in the page's script.
STATIC, VIRTUAL, ABSTRACT, GENERIC, NO_CODE, CONST, READ, WRITE, FIELD_EVENT = (1 << i for i in range(9))


def warn(text):
    print("warning: " + text, file=sys.stderr)


def plan_wrappers(dump_path):
    """gen_wrappers' Gen with all names decided, for the assemblies it covers by default. Writes nothing."""
    made = []

    class Planned(gen_wrappers.Gen):
        def write(self, outdir):
            made.append(self)

    original, argv = gen_wrappers.Gen, sys.argv
    gen_wrappers.Gen, sys.argv = Planned, ["gen_wrappers.py", dump_path, ""]
    try:
        gen_wrappers.main()
    finally:
        gen_wrappers.Gen, sys.argv = original, argv
    return made[0]


class Wrapper:
    """The C# names in one generated wrapper, found by reading its code."""

    def __init__(self, gen, c):
        out = []
        gen.emit_class(c, out)
        self.methods, self.fields, self.hooks, self.listen = {}, {}, {}, {}
        lookups, field_lookups = {}, {}
        name = event = None
        for line in "\n".join(out).split("\n"):
            if m := re.search(r" _m(\d+) => __m\d+\.IsNull \? \(__m\d+ = M\.Class\.Method\((.*)\)\) : ", line):
                lookups[m[1]] = tuple(re.findall(r'"((?:[^"\\]|\\.)*)"', m[2]))
            elif m := re.search(r' _f(\d+) => __f\d+\.IsNull \? \(__f\d+ = M\.Class\.Field\("(.*)"\)\) : ', line):
                field_lookups[m[1]] = m[2]
            elif m := re.search(r"Il2CppMethod @?(\w+) => _m(\d+);$", line):
                self.hooks[lookups[m[2]]] = m[1]
            elif m := re.search(r"GameListener (Listen\w+)\((.*) action\) =>$", line):
                event = m[1] + "(" + re.sub(r"global::(?:\w+\.)*", "", m[2]) + ")"
            elif event and (m := re.search(r'GameEvent\.Listen\(M\.Class, \w+, "(.*?)"', line)):
                self.listen[m[1]] = event
                event = None
            elif m := re.search(r"^    public .* @?(\w+) \{ get => .*?\b_f(\d+)\.", line):
                self.fields[field_lookups[m[2]]] = m[1]
            elif m := re.search(r"^    (?:\[[^\]]*FieldOffset\(\d+\)\] )?public .* @?(\w+)(?:;| \{ get => .*)$", line):
                self.fields[m[1]] = m[1]
                if m[1].startswith("f_"):   # renamed because its name was taken
                    self.fields.setdefault(m[1][2:], m[1])
            elif m := re.search(r"^    public [^(={]* @?(\w+)$|^    public .*? @?(\w+)\(", line):
                name = m[1] or m[2]
            elif m := re.search(r"\b_m(\d+)\.(?:InvokeRaw|ForObject)\(", line):
                self.methods[lookups[m[1]]] = name


class Guide:
    def __init__(self, gen, notes):
        self.gen = gen
        self.notes = notes
        self.dotted = {}   # il2cpp's name in types ("Outer.Inner", generics without `1) -> class key
        for k in gen.classes:
            self.dotted.setdefault(re.sub(r"`\d+", "", k).replace("/", "."), k)
        self.types, self.type_index = [], {}
        self.assemblies = []
        self.full = [k for k, c in gen.classes.items() if self.is_game(c) or k in notes]
        self.full.sort(key=str.lower)
        self.index = {k: i for i, k in enumerate(self.full)}
        self.names_only = []

    def is_game(self, c):
        k = c
        while k:
            if k["name"].startswith(("<", "__", "IFE_", "UnitySourceGenerated")) or k["name"] == "TypeHandle":
                return False
            if "declaring" not in k:
                break
            k = self.gen.classes.get(k["declaring"])
        return bool(k) and c["asm"].startswith(GAME_ASSEMBLIES) and k["ns"] not in COMPILER_NAMESPACES

    def ref(self, key):
        """The number of a class in the page, adding it by name only if it isn't there yet."""
        if key not in self.index:
            self.index[key] = len(self.full) + len(self.names_only)
            self.names_only.append(key)
        return self.index[key]

    def type(self, name):
        """The number of a type: a list of texts and class numbers, such as ["List<", 12, ">"]."""
        if name in self.type_index:
            return self.type_index[name]
        parts = []

        def text(s):
            if parts and isinstance(parts[-1], str):
                parts[-1] += s
            else:
                parts.append(s)

        if name.endswith("&"):
            text("ref ")
        for bit in re.findall(r"[^<>,\[\]&*\s]+|[<>,\[\]*]", name):
            key = self.dotted.get(bit)
            if bit in gen_wrappers.PRIM_BY_NAME:
                text(gen_wrappers.PRIM_BY_NAME[bit])
            elif bit in ("System.Void", "System.String", "System.Object"):
                text(bit[7:].lower())
            elif key and "<" not in key:
                parts.append(self.ref(key))
            elif bit == ",":
                text(", ")
            else:
                text(bit.split(".")[-1])
        self.type_index[name] = len(self.types)
        self.types.append(parts)
        return self.type_index[name]

    def head(self, key):
        c = self.gen.classes[key]
        if c["asm"] not in self.assemblies:
            self.assemblies.append(c["asm"])
        r = {"k": key, "a": self.assemblies.index(c["asm"]), "d": c["kind"]}
        root = self.gen.root(c)
        if root and root["ns"]:
            r["ns"] = root["ns"]
        for names in (self.gen.wrap, self.gen.enums, self.gen.structs):
            if key in names:
                r["w"] = names[key].replace("global::", "")
        return r

    def enum_values(self, c):
        base = gen_wrappers.PRIM_BY_NAME.get(c.get("enumBase"), "int")
        bits = gen_wrappers.ENUM_BITS.get(base, 32)
        for f in c["fields"]:
            if f.get("literal") and "value" in f:
                v = f["value"] & ((1 << bits) - 1)
                if base in ("sbyte", "short", "int", "long") and v >> (bits - 1):
                    v -= 1 << bits
                yield [f["name"], str(v)]

    def ancestors(self, c):
        while c := self.gen.classes.get(c.get("parent")):
            yield c

    def full_class(self, key):
        c = self.gen.classes[key]
        r = self.head(key)
        note = self.notes.get(key, {})
        members = note.get("members", {})
        for short, name in (("s", "summary"), ("q", "sure"), ("u", "use"), ("r", "area")):
            if note.get(name):
                r[short] = note[name]
        if members:
            shown = r["n"] = {}
            for m, n in members.items():
                name = self.shown_name(c, m)
                if name in shown:   # get_X and set_X, say
                    shown[name][0] += " " + n["note"]
                else:
                    shown[name] = [n["note"], n["sure"]]
        if c["kind"] == "enum":
            r["v"] = list(self.enum_values(c))
            return r

        if c.get("parent") not in (None, "System.Object", "System.ValueType"):
            r["p"] = self.type(re.sub(r"`\d+", "", c["parent"]).replace("/", "."))
        if key in self.gen.wrap and self.gen.is_singleton(c):
            r["I"] = 1
        if any(self.gen.key(a) == "UnityEngine.MonoBehaviour" for a in self.ancestors(c)):
            r["M"] = 1
        w = Wrapper(self.gen, c) if "w" in r else None

        def names(found, game_name):
            """0: the same name in C#, "": not in the wrapper."""
            return 0 if w is None or found == game_name else found or ""

        def signature(m):
            return (m["name"], *(p["type"]["name"] for p in m["params"]))

        by_name = defaultdict(list)
        for m in c["methods"]:
            by_name[m["name"]].append(m)
        hidden = set()

        events = []
        for m in c["methods"]:
            if m["name"].startswith("add_") and len(m["params"]) == 1:
                name = m["name"][4:]
                hidden |= {name, "add_" + name, "remove_" + name}
                events.append([name, self.type(m["params"][0]["type"]["name"]), STATIC if m.get("static") else 0,
                               w.listen.get(name, "") if w else ""])
        done = {e[0] for e in events}
        for f in c["fields"]:
            if w and f["name"] in w.listen and f["name"] not in done:
                events.append([f["name"], self.type(f["type"]["name"]), FIELD_EVENT | (STATIC if f.get("static") else 0),
                               w.listen[f["name"]]])

        properties = []
        for p in c["properties"]:
            get = next((m for m in by_name[p.get("get")] if not m["params"]), None)
            set_ = next((m for m in by_name[p.get("set")] if len(m["params"]) == 1), None)
            if not (get or set_):
                continue   # an indexer: its get_Item and set_Item stay with the methods
            hidden |= {p.get("get"), p.get("set")} - {None}
            flags = (READ if get else 0) | (WRITE if set_ else 0) | (STATIC if (get or set_).get("static") else 0)
            found = w and (w.methods.get(signature(get or set_)))
            properties.append([p["name"], self.type((get["ret"] if get else set_["params"][0]["type"])["name"]),
                               flags, names(found, p["name"])])

        fields = []
        for f in c["fields"]:
            if f["name"] in hidden or (f["name"].startswith("__") or "<" in f["name"]) and f["name"] not in r.get("n", ()):
                continue
            flags = (CONST if f.get("literal") else STATIC if f.get("static") else 0)
            fields.append([f["name"], self.type(f["type"]["name"]), flags,
                           0 if f.get("literal") else names(w and w.fields.get(f["name"]), f["name"])])

        methods = []
        for m in c["methods"]:
            n = m["name"]
            if n in hidden or (n.startswith((".", "__")) or "<" in n) and n not in r.get("n", ()):
                continue
            flags = sum(bit for bit, k in ((STATIC, "static"), (VIRTUAL, "virtual"), (ABSTRACT, "abstract"), (GENERIC, "generic"))
                        if m.get(k))
            if not m.get("code") and not m.get("abstract") and not m.get("generic") and not c.get("generic"):
                flags |= NO_CODE
            params = [x for p in m["params"] for x in (p["name"], self.type(p["type"]["name"]))]
            found = w and w.methods.get(signature(m))
            hook = w.hooks.get(signature(m), 0) if w else 0
            methods.append([n, self.type(m["ret"]["name"]), params, flags, names(found, n), 0 if hook in (found, n) else hook])

        for short, rows in (("e", events), ("o", properties), ("f", fields), ("m", methods)):
            if rows:
                r[short] = rows
        return r

    @staticmethod
    def shown_name(c, member):
        """Notes on get_X, add_X or X's backing field are shown at X, those on an indexer at its get_Item."""
        params = {m["name"]: len(m["params"]) for m in c["methods"]}
        for p in c["properties"]:
            if params.get(p.get("get"), 0) > 0 or params.get(p.get("set"), 0) > 1:
                if member == p["name"]:
                    return p.get("get") or p["set"]
            elif member in (p.get("get"), p.get("set")):
                return p["name"]
        shown = {p["name"] for p in c["properties"]} | {m["name"][4:] for m in c["methods"] if m["name"].startswith("add_")}
        m = re.match(r"^(?:add_|remove_)(.+)$|^<(.+)>k__BackingField$", member)
        name = m and (m[1] or m[2])
        return name if name in shown else member

    def data(self):
        classes = [self.full_class(k) for k in self.full]
        # parents and types may have added names, and those are all by now
        return {"full": len(classes), "classes": classes + [self.head(k) for k in self.names_only],
                "types": self.types, "asms": self.assemblies}


def member_names(c):
    return {x["name"] for part in ("fields", "properties", "methods") for x in c[part]} \
        | {m["name"][4:] for m in c["methods"] if m["name"].startswith("add_")}


def suggest(name, names):
    close = difflib.get_close_matches(name, names, 1)
    return f" (did you mean {close[0]}?)" if close else ""


def read_notes(folder, gen):
    """All notes files in one, checked against the dump."""
    notes, source = {}, {}

    def sure(note, where):
        if note.get("sure") not in SURE:
            warn(f"{where}: \"sure\" is {note.get('sure')!r}, taken as a guess")
            return "guess"
        return note["sure"]

    def text(note, field, where):
        value = note.get(field)
        if value is not None and not isinstance(value, str):
            warn(f"{where}: \"{field}\" is not text, left out")
            return None
        return value

    for path in sorted(glob.glob(os.path.join(folder, "*.json"))):
        file = os.path.basename(path)
        try:
            with open(path, encoding="utf-8-sig") as fh:
                content = json.load(fh)
        except ValueError as e:
            warn(f"{file} left out: {e}")
            continue
        if not isinstance(content, dict):
            warn(f"{file} left out: it isn't an object")
            continue
        for key, note in content.items():
            where = f"{file}: {key}"
            c = gen.classes.get(key)
            if c is None:
                warn(f"{where}: no such class{suggest(key, gen.classes)}")
                continue
            if not isinstance(note, dict):
                warn(f"{where}: not an object, left out")
                continue
            merged = notes.setdefault(key, {"members": {}})
            for field in ("area", "summary", "use"):
                value = text(note, field, where)
                if not value:
                    continue
                if field in merged:
                    if merged[field] != value:
                        warn(f"{where}: {source[key]} has another {field}, which is kept")
                    continue
                merged[field] = value
                if field == "summary":
                    merged["sure"] = sure(note, where)
            source.setdefault(key, file)
            members = note.get("members") or {}
            if not isinstance(members, dict):
                warn(f"{where}: \"members\" is not an object, left out")
                continue
            for name, member in members.items():
                at = f"{where}: {name}"
                if name not in member_names(c):
                    parent = c
                    while parent and name not in member_names(parent):
                        parent = gen.classes.get(parent.get("parent"))
                    warn(f"{at}: no such member" + (f", it belongs to {gen.key(parent)}" if parent else suggest(name, member_names(c))))
                    continue
                if not isinstance(member, dict) or not text(member, "note", at):
                    warn(f"{at}: no note in it, left out")
                    continue
                if name in merged["members"]:
                    warn(f"{at}: there is another note for it, which is kept")
                    continue
                merged["members"][name] = {"note": member["note"], "sure": sure(member, at)}
    return notes


PAGE = r"""<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>H3VR2 guide</title>
<style>
:root {
  color-scheme: light dark;
  --bg: #fff; --side: #f4f5f6; --ink: #1d2125; --dim: #5b646d; --line: #dcdfe3; --code: #f0f2f4;
  --link: #0b5cad; --mark: #fff0b8; --tested: #17653a; --clear: #0b5cad; --guess: #8a4b00;
  --mono: ui-monospace, "Cascadia Mono", Consolas, "Roboto Mono", Menlo, monospace;
}
@media (prefers-color-scheme: dark) { :root:not([data-theme=light]) {
  --bg: #16191c; --side: #1c2024; --ink: #e3e6e9; --dim: #9ba5ae; --line: #343a40; --code: #23282d;
  --link: #7ab8f5; --mark: #4b3f12; --tested: #7fd3a0; --clear: #7ab8f5; --guess: #f0b266;
} }
:root[data-theme=dark] {
  color-scheme: dark;
  --bg: #16191c; --side: #1c2024; --ink: #e3e6e9; --dim: #9ba5ae; --line: #343a40; --code: #23282d;
  --link: #7ab8f5; --mark: #4b3f12; --tested: #7fd3a0; --clear: #7ab8f5; --guess: #f0b266;
}
:root[data-theme=light] { color-scheme: light; }
* { box-sizing: border-box; }
html { scroll-padding-top: 4.5rem; }
body { margin: 0; background: var(--bg); color: var(--ink); font: 1rem/1.5 system-ui, "Segoe UI", sans-serif; }
a { color: var(--link); text-decoration: none; }
a:hover { text-decoration: underline; }
:focus-visible { outline: 2px solid var(--link); outline-offset: 2px; border-radius: 3px; }
h1:focus { outline: none; }
code, pre, .sig, h1.name { font-family: var(--mono); }
code { background: var(--code); padding: .1em .3em; border-radius: 3px; font-size: .9em; overflow-wrap: anywhere; }
pre { background: var(--code); padding: .8rem 1rem; border-radius: 6px; overflow-x: auto; font-size: .875rem; }
button, input { font: inherit; color: inherit; }
button { background: var(--bg); border: 1px solid var(--line); border-radius: 6px; padding: .4rem .7rem; cursor: pointer; }
button:hover { border-color: var(--dim); }
button[aria-pressed=true] { background: var(--ink); color: var(--bg); border-color: var(--ink); }
header { position: sticky; top: 0; z-index: 2; display: flex; gap: .6rem; align-items: center;
  padding: .6rem 1rem; background: var(--bg); border-bottom: 1px solid var(--line); }
header > a { font-weight: 650; color: var(--ink); white-space: nowrap; padding: .4rem 0; }
#q { flex: 1; min-width: 0; padding: .45rem .7rem; border: 1px solid var(--dim); border-radius: 6px; background: var(--bg); }
#layout { display: grid; grid-template-columns: 18rem minmax(0, 1fr); }
nav { background: var(--side); border-right: 1px solid var(--line); padding: 1rem; overflow-y: auto;
  position: sticky; top: 3.7rem; height: calc(100vh - 3.7rem); font-size: .9rem; }
nav h2 { font-size: .9rem; margin: 0 0 .4rem; }
nav h2 + details { margin-top: 0; }
nav div + h2 { margin-top: 1.4rem; }
nav summary { padding: .25rem 0; cursor: pointer; overflow-wrap: anywhere; }
nav ul { list-style: none; margin: 0 0 .5rem; padding: 0 0 0 .9rem; }
nav li a { display: block; padding: .15rem .3rem; overflow-wrap: anywhere; }
nav li.in { padding-left: .9rem; }
nav a[aria-current] { background: var(--mark); color: var(--ink); border-radius: 3px; }
.n { color: var(--dim); font-size: .85em; }
main { padding: 1.2rem 1.6rem 5rem; max-width: 62rem; min-width: 0; }
h1 { font-size: 1.6rem; line-height: 1.25; margin: .2rem 0 .6rem; overflow-wrap: anywhere; }
h1.name { font-size: 1.45rem; }
main h2 { font-size: 1.1rem; margin: 2rem 0 .3rem; padding-bottom: .3rem; border-bottom: 1px solid var(--line); }
p { margin: .5rem 0; max-width: 44rem; overflow-wrap: anywhere; }
dl { display: grid; grid-template-columns: max-content minmax(0, 1fr); gap: .25rem 1rem; margin: 1rem 0; font-size: .95rem; }
dt { color: var(--dim); }
dd { margin: 0; overflow-wrap: anywhere; }
.badge { display: inline-block; font-size: .75rem; line-height: 1.3; padding: .05rem .45rem; border: 1px solid; border-radius: 9px; }
.tested { color: var(--tested); } .clear { color: var(--clear); } .guess { color: var(--guess); }
.badge.guess { border-style: dashed; }
.mem { padding: .5rem .4rem; border-bottom: 1px solid var(--line); }
.mem.at { background: var(--mark); }
.sig { font-size: .875rem; overflow-wrap: anywhere; }
.sig b { font-weight: 650; }
.sig b a { color: inherit; }
.mem p { margin: .2rem 0 .1rem; }
.sub { color: var(--dim); font-size: .85rem; }
.cols { columns: 17rem; padding: 0; list-style: none; margin: .5rem 0; font-size: .92rem; }
.cols li { break-inside: avoid; padding: .1rem 0; overflow-wrap: anywhere; }
.res { list-style: none; margin: .8rem 0; padding: 0; }
.res a { display: block; color: var(--ink); padding: .5rem .4rem; border-bottom: 1px solid var(--line); }
.res a:hover, .res a:focus { background: var(--side); text-decoration: none; }
.res .t { font-family: var(--mono); font-size: .9rem; overflow-wrap: anywhere; }
.res .t b { color: var(--link); }
.chips { display: flex; flex-wrap: wrap; gap: .4rem; }
.chips button { padding: .25rem .6rem; font-size: .9rem; }
.filter { width: 100%; max-width: 24rem; padding: .4rem .6rem; border: 1px solid var(--dim); border-radius: 6px; background: var(--bg); margin-top: 1rem; }
details.more > summary { cursor: pointer; padding: .3rem 0; }
[hidden] { display: none !important; }
#browse { display: none; }
@media (max-width: 48rem) {
  #layout { display: block; }
  #browse { display: block; }
  header { padding: .5rem .7rem; }
  header > a { display: none; }
  nav { display: none; position: static; height: auto; border: 0; font-size: 1rem; }
  nav summary, nav li a { padding: .5rem .2rem; }
  .browsing nav { display: block; }
  .browsing main { display: none; }
  main { padding: 1rem .9rem 4rem; }
  dl { grid-template-columns: 1fr; gap: 0; }
  dd { margin-bottom: .5rem; }
}
</style>
</head>
<body>
<header>
  <a href="#">H3VR2 guide</a>
  <button id="browse" aria-expanded="false" aria-controls="nav">Browse</button>
  <input id="q" type="search" placeholder="Search classes, members, notes" aria-label="Search the guide" autocomplete="off" spellcheck="false">
  <button id="theme">Dark</button>
</header>
<div id="layout">
  <nav id="nav" aria-label="Browse classes"></nav>
  <main id="main"></main>
</div>
<noscript>This page needs JavaScript.</noscript>
<script id="data" type="application/json">@DATA@</script>
<script>
"use strict";
const D = JSON.parse(document.getElementById("data").textContent);
const C = D.classes, FULL = D.full;
const STATIC = 1, VIRTUAL = 2, ABSTRACT = 4, GENERIC = 8, NO_CODE = 16, CONST = 32, READ = 64, WRITE = 128, FIELD_EVENT = 256;
const $ = id => document.getElementById(id);
const main = $("main"), nav = $("nav"), q = $("q");
const SURE = {
  tested: "Seen working in our own in-game tests or mods.",
  clear: "The name and types leave no real doubt.",
  guess: "A guess. Try it before you rely on it."
};
const UNITY_MESSAGES = new Set(("Awake Start OnEnable OnDisable OnDestroy Update LateUpdate FixedUpdate OnCollisionEnter OnCollisionStay " +
  "OnCollisionExit OnTriggerEnter OnTriggerStay OnTriggerExit OnApplicationPause OnApplicationFocus OnApplicationQuit OnValidate Reset " +
  "OnDrawGizmos OnDrawGizmosSelected OnBecameVisible OnBecameInvisible OnTransformParentChanged OnTransformChildrenChanged " +
  "OnParticleCollision OnJointBreak OnAnimatorMove OnAnimatorIK").split(" "));

// All text goes into the page through here, as text and never as HTML.
function h(tag, attrs, ...kids) {
  const e = document.createElement(tag);
  for (const [k, v] of Object.entries(attrs || {})) {
    if (v == null || v === false) continue;
    if (k.startsWith("on")) e.addEventListener(k.slice(2), v);
    else e.setAttribute(k, v === true ? "" : v);
  }
  e.append(...kids.flat(Infinity).filter(x => x != null && x !== false && x !== ""));
  return e;
}

const byKey = new Map(C.map((c, i) => [c.k, i]));
const byShort = new Map();   // "Player" -> class number, or -1 if there are several
C.forEach((c, i) => {
  c.i = i;
  const path = c.ns && c.k.startsWith(c.ns + ".") ? c.k.slice(c.ns.length + 1) : c.k;
  c.short = path.replace(/`\d+/g, "").replaceAll("/", ".");
  c.low = c.short.toLowerCase();
  if (i < FULL) byShort.set(c.short, byShort.has(c.short) ? -1 : i);
});

const hash = (c, member) => "#" + (c.k + (member ? ":" + member : "")).replace(/[^\w.\/:]/g, encodeURIComponent);
const link = (c, text) => h("a", {href: hash(c), title: c.k}, text || c.short);
const plural = (n, one, many) => n.toLocaleString("en") + " " + (n === 1 ? one : many || one + "s");
const type = t => D.types[t].map(p => typeof p === "number" ? link(C[p]) : p);
const badge = sure => h("span", {class: "badge " + sure, title: SURE[sure]}, sure);

// Notes are plain text; `code` in backticks, and a class name in them is a link.
function prose(text) {
  return text.split(/(`[^`\n]+`)/).map(part => {
    if (!/^`.+`$/.test(part)) return part;
    const name = part.slice(1, -1), [cls, member] = name.split(":");
    let i = byKey.get(cls);
    if (i === undefined) i = byShort.get(cls);
    const code = h("code", {}, name);
    return i >= 0 ? h("a", {href: hash(C[i], member)}, code) : code;
  });
}
const paragraphs = text => text.split(/\n\s*\n/).map(p => h("p", {}, prose(p)));

// --- who uses what: worked out once, when the first class is opened ---
let links;
function connections() {
  if (links) return links;
  links = {derived: new Map(), nested: new Map(), held: new Map(), methods: new Map()};
  const add = (map, i, item) => map.has(i) ? map.get(i).push(item) : map.set(i, [item]);
  for (let i = 0; i < FULL; i++) {
    const c = C[i];
    if (c.p !== undefined) for (const p of D.types[c.p]) if (typeof p === "number") add(links.derived, p, c);
    const cut = c.k.lastIndexOf("/");
    if (cut > 0 && byKey.has(c.k.slice(0, cut))) add(links.nested, byKey.get(c.k.slice(0, cut)), c);
    const seen = new Set();
    const uses = (map, kind, t, member) => {
      for (const p of D.types[t]) {
        if (typeof p !== "number" || p === i || seen.has(kind + p + ":" + member)) continue;
        seen.add(kind + p + ":" + member);
        add(map, p, [c, member]);
      }
    };
    for (const x of [...c.f || [], ...c.o || [], ...c.e || []]) uses(links.held, "h", x[1], x[0]);
    for (const m of c.m || []) {
      uses(links.methods, "m", m[1], m[0]);
      for (let j = 1; j < m[2].length; j += 2) uses(links.methods, "m", m[2][j], m[0]);
    }
  }
  return links;
}

// --- a class ---
function memberRow(c, name, sig, subs, noteFor) {
  const note = noteFor && c.n && c.n[name];
  return h("div", {class: "mem", "data-m": name, "data-t": (name + " " + (note ? note[0] : "")).toLowerCase()},
    h("div", {class: "sig"}, sig),
    subs.length ? h("div", {class: "sub"}, subs.map((s, i) => [i ? " · " : "", s])) : null,
    note ? h("p", {}, badge(note[1]), " ", prose(note[0])) : null);
}

function section(c, title, rows, make) {
  if (!rows || !rows.length) return null;
  const noted = x => c.n && c.n[x[0]] ? 0 : 1;
  const seen = new Set();   // the note is on the first of several overloads
  return h("section", {"data-members": true}, h("h2", {}, title, " ", h("span", {class: "n"}, rows.length)),
    [...rows].sort((a, b) => noted(a) - noted(b)).map(x => {
      const first = !seen.has(x[0]);
      seen.add(x[0]);
      const [sig, subs] = make(x, h("b", {}, h("a", {href: hash(c, x[0])}, x[0])));
      return memberRow(c, x[0], sig, subs, first);
    }));
}

function inWrapper(c, name) {
  if (!c.w || name === 0) return [];
  return name === "" ? ["not in H3Lib's wrapper"] : [["in C#: ", h("code", {}, name)]];
}

function usedBy(title, uses) {
  if (!uses) return null;
  const by = new Map();
  for (const [c, m] of uses) by.has(c) ? by.get(c).push(m) : by.set(c, [m]);
  return h("details", {class: "more"}, h("summary", {}, title, " ", h("span", {class: "n"}, plural(by.size, "class", "classes"))),
    h("ul", {class: "cols"}, [...by].map(([c, ms]) => h("li", {}, link(c), " ",
      h("span", {class: "sub"}, ms.slice(0, 4).map((m, i) => [i ? ", " : "", h("a", {href: hash(c, m)}, m)]),
        ms.length > 4 ? " and " + (ms.length - 4) + " more" : "")))));
}

function lineage(c) {
  const line = [];
  while (c && c.p !== undefined) {
    line.push(c.p);
    const first = D.types[c.p].find(p => typeof p === "number");
    c = typeof D.types[c.p][0] === "number" ? C[first] : null;
  }
  return line;
}

function inherited(c) {
  return lineage(c).map(t => C[D.types[t][0]]).filter(p => p && p.i < FULL && (p.m || p.o || p.f || p.e)).map(p => {
    const names = [...new Set([...p.e || [], ...p.o || [], ...p.m || [], ...p.f || []].map(x => x[0]))];
    const d = h("details", {class: "more"}, h("summary", {}, "From ", p.short, " ", h("span", {class: "n"}, names.length)));
    d.addEventListener("toggle", () => d.append(h("ul", {class: "cols"}, names.map(n => h("li", {},
      h("a", {href: hash(p, n)}, n), p.n && p.n[n] ? h("span", {class: "sub"}, " has a note") : "")))), {once: true});
    return d;
  });
}

function showClass(c, member) {
  const L = connections(), kids = [], i = c.i, only = i >= FULL;
  const line = lineage(c), outer = c.k.lastIndexOf("/") > 0 ? byKey.get(c.k.slice(0, c.k.lastIndexOf("/"))) : undefined;
  kids.push(h("h1", {class: "name", tabindex: -1}, c.short));
  if (c.s) kids.push(paragraphs(c.s), h("p", {}, badge(c.q), " ", h("span", {class: "sub"}, SURE[c.q])));
  else if (!only) kids.push(h("p", {class: "sub"}, "No notes on this one yet. The rest of the page comes from the game's metadata."));
  if (only) kids.push(h("p", {class: "sub"}, "Not the game's own code, so only its name is here. For Unity's classes, see Unity's scripting manual."));
  if (c.u) kids.push(h("pre", {tabindex: 0}, h("code", {style: "padding:0;background:none"}, c.u)));
  const facts = [
    ["Game name", h("code", {}, c.k)],
    ["Kind", c.d + (c.I ? "; the game has one of it" : "")],
    c.w ? ["In H3Lib", h("code", {}, c.w)] : ["In H3Lib", "no wrapper"],
    c.I ? ["Get it with", h("code", {}, c.w.split(".").pop() + ".I")] : null,
    line.length ? ["Parent", line.map((t, n) => [n ? " → " : "", type(t)])] : null,
    outer !== undefined ? ["Inside", link(C[outer])] : null,
    c.r ? ["Area", c.r] : null,
    ["Assembly", D.asms[c.a]]
  ];
  kids.push(h("dl", {}, facts.filter(Boolean).map(([a, b]) => [h("dt", {}, a), h("dd", {}, b)])));

  const count = ["e", "o", "f", "m", "v"].reduce((n, k) => n + (c[k] || []).length, 0);
  if (count > 25) kids.push(h("input", {class: "filter", type: "search", placeholder: "Filter these " + count + " members",
    "aria-label": "Filter the members of " + c.short, oninput: e => {
      const words = e.target.value.toLowerCase().split(/\s+/);
      for (const s of main.querySelectorAll("[data-members]")) {
        let any = false;
        for (const m of s.querySelectorAll(".mem")) any = !(m.hidden = !words.every(w => m.dataset.t.includes(w))) || any;
        s.hidden = !any;
      }
    }}));

  kids.push(section(c, "Values", c.v, (x, name) => [[name, " = " + x[1]], []]));
  kids.push(section(c, "Events", c.e, (x, name) => [[x[2] & STATIC ? "static " : "", type(x[1]), " ", name],
    [x[3] ? ["listen with ", h("code", {}, x[3])] : "no Listen function in H3Lib", ...x[2] & FIELD_EVENT ? ["a field the game uses as an event"] : []]]));
  kids.push(section(c, "Methods", c.m, (x, name) => {
    const args = [];
    for (let j = 0; j < x[2].length; j += 2) args.push(j ? ", " : "", type(x[2][j + 1]), " ", x[2][j]);
    const f = x[3];
    return [[f & STATIC ? "static " : f & ABSTRACT ? "abstract " : f & VIRTUAL ? "virtual " : "", type(x[1]), " ", name, "(", args, ")"],
      [...c.M && UNITY_MESSAGES.has(x[0]) ? ["called by Unity"] : [],
       ...f & GENERIC ? ["generic"] : [], ...f & NO_CODE ? ["no code in the game"] : [],
       ...inWrapper(c, x[4]), ...x[5] ? [["to hook: ", h("code", {}, "Methods." + x[5])]] : []]];
  }));
  kids.push(section(c, "Properties", c.o, (x, name) => [[x[2] & STATIC ? "static " : "", type(x[1]), " ", name],
    [...x[2] & WRITE ? (x[2] & READ ? [] : ["write only"]) : ["read only"], ...inWrapper(c, x[3])]]));
  kids.push(section(c, "Fields", c.f, (x, name) => [[x[2] & CONST ? "const " : x[2] & STATIC ? "static " : "", type(x[1]), " ", name], inWrapper(c, x[3])]));

  const list = (title, cs) => cs && [h("h2", {}, title, " ", h("span", {class: "n"}, cs.length)), h("ul", {class: "cols"}, cs.map(x => h("li", {}, link(x))))];
  const inh = inherited(c);
  if (inh.length) kids.push(h("h2", {}, "Inherited members"), inh);
  kids.push(list("Classes inside it", L.nested.get(i)), list("Classes based on it", L.derived.get(i)));
  const held = usedBy("In fields, properties and events of", L.held.get(i)), taken = usedBy("In methods of", L.methods.get(i));
  if (held || taken) kids.push(h("h2", {}, "Used by"), held, taken);
  show(c.short, kids);

  const rows = member ? [...main.querySelectorAll(".mem")].filter(m => m.dataset.m === member) : [];
  if (rows.length) {
    rows.forEach(r => r.classList.add("at"));
    rows[0].scrollIntoView({block: "center"});
    rows[0].querySelector("b a").focus({preventScroll: true});
  } else {
    scrollTo(0, 0);
    main.querySelector("h1").focus({preventScroll: true});
  }
}

function show(title, kids) {
  document.title = title ? title + " - H3VR2 guide" : "H3VR2 guide";
  main.replaceChildren(...kids.flat(Infinity).filter(Boolean));
}

// --- search ---
const KINDS = [["all", "All"], ["class", "Classes"], ["method", "Methods"], ["field", "Fields and properties"], ["event", "Events"], ["value", "Enum values"], ["note", "Only with notes"]];
let entries, kind = "all";
function searchIndex() {
  if (entries) return entries;
  entries = [];
  for (const c of C) {
    const key = c.k.toLowerCase(), done = new Map();
    entries.push({c, kind: "class", name: c.short, low: c.low, hay: key + " " + c.low + " " + (c.s || "").toLowerCase(), note: c.s, sure: c.q});
    for (const [part, what] of [["m", "method"], ["o", "field"], ["f", "field"], ["e", "event"], ["v", "value"]]) {
      for (const x of c[part] || []) {
        if (done.get(x[0]) === what) continue;   // overloads
        done.set(x[0], what);
        const note = c.n && c.n[x[0]], low = x[0].toLowerCase().replace(/^_+/, "");
        entries.push({c, kind: what, name: x[0], member: x[0], low,
          hay: key + " " + x[0].toLowerCase() + " " + (part === "e" ? x[3].toLowerCase() + " " : "") + (note ? note[0].toLowerCase() : ""),
          note: note && note[0], sure: note && note[1]});
      }
    }
  }
  return entries;
}

function score(e, words, joined) {
  let s = 0;
  const plain = e.name.replace(/^_+/, "");
  for (const w of words) {
    if (!e.hay.includes(w)) return -1;
    const at = e.low.indexOf(w);
    if (at === 0) s += e.low.length === w.length ? 100 : 60;
    else if (at > 0) s += /[A-Z]/.test(plain[at]) || /[^A-Za-z]/.test(plain[at - 1]) ? 40 : 20;
    else if (e.c.low.includes(w)) s += e.c.low === w ? 25 : 12;
    else s += 4;
  }
  if (words.length > 1 && e.low.includes(joined)) s += 40;
  if (e.kind === "class") s += 12;
  if (e.note) s += 12;
  if (e.c.i >= FULL) s -= 15;
  return s - Math.min(e.low.length, 60) / 6;
}

function find(text) {
  const words = text.toLowerCase().split(/[\s.:\/]+/).filter(Boolean), joined = words.join("");
  const found = [];
  if (!words.length) return found;
  for (const e of searchIndex()) {
    if (kind === "note" ? !e.note : kind !== "all" && e.kind !== kind) continue;
    const s = score(e, words, joined);
    if (s >= 0 || words.every(w => e.hay.includes(w))) found.push([s, e]);
  }
  return found.sort((a, b) => b[0] - a[0]).map(x => x[1]);
}

function excerpt(text, words) {
  const at = Math.max(0, ...words.map(w => text.toLowerCase().indexOf(w)));
  const from = at < 90 ? 0 : text.lastIndexOf(" ", at - 50) + 1;
  return (from ? "... " : "") + text.slice(from, from + 170) + (text.length > from + 170 ? "..." : "");
}

function showSearch(text, unknown) {
  const found = find(text), words = text.toLowerCase().split(/\s+/).filter(Boolean);
  const list = h("ul", {class: "res"});
  const more = h("button", {onclick: () => add()}, "Show more");
  let shown = 0;
  const add = () => {
    const from = shown;
    for (const e of found.slice(shown, shown += 60)) list.append(h("li", {}, h("a", {href: hash(e.c, e.member)},
      h("div", {class: "t"}, e.member ? [e.c.short + ".", h("b", {}, e.name)] : h("b", {}, e.name),
        " ", h("span", {class: "n"}, e.kind === "class" ? e.c.d : e.kind), " ", e.sure ? badge(e.sure) : ""),
      e.note ? h("div", {class: "sub"}, excerpt(e.note.replaceAll("`", ""), words)) : e.member ? null : h("div", {class: "sub"}, e.c.k))));
    more.hidden = shown >= found.length;
    if (from) list.children[from].firstChild.focus();
  };
  add();
  show("Search: " + text, [h("div", {class: "chips", role: "group", "aria-label": "What to search"}, KINDS.map(([k, label]) =>
      h("button", {"aria-pressed": String(kind === k), "data-kind": k, onclick: () => { kind = k; showSearch(text); main.querySelector("[data-kind=" + k + "]").focus(); }}, label))),
    unknown ? h("p", {}, "The guide has no class called " + unknown + ". The closest matches:") : null,
    h("p", {class: "sub", role: "status"}, found.length ? plural(found.length, "result") : "Nothing found for \"" + text + "\". Try fewer or shorter words" + (kind === "all" ? "." : ", or search All.")),
    list, more]);
}

// --- start page and browsing ---
const areas = new Map(), spaces = new Map();
function group() {
  const put = (map, name, c) => map.has(name) ? map.get(name).push(c) : map.set(name, [c]);
  for (let i = 0; i < FULL; i++) {
    const c = C[i];
    let o = c;   // a nested class is in the area of the class around it
    while (o && !o.r) o = o.k.includes("/") ? C[byKey.get(o.k.slice(0, o.k.lastIndexOf("/")))] : null;
    if (o) put(areas, o.r, c);
    put(spaces, c.ns || "(no namespace)", c);
  }
}

function folder(name, cs) {
  const d = h("details", {}, h("summary", {}, name.split(/(?<=\.)/).map(s => [s, h("wbr")]), " ", h("span", {class: "n"}, cs.length)));
  d.addEventListener("toggle", () => {
    d.append(h("ul", {}, cs.map(c => h("li", {class: c.k.includes("/") ? "in" : null}, link(c)))));
    markCurrent();
  }, {once: true});
  return d;
}

function markCurrent() {
  const c = current();
  for (const a of nav.querySelectorAll("a")) {
    if (c && a.title === c.k) a.setAttribute("aria-current", "page");
    else a.removeAttribute("aria-current");
  }
}

function fillNav() {
  const sorted = map => [...map].sort((a, b) => a[0].localeCompare(b[0]));
  nav.append(h("h2", {}, "By area"), h("div", {}, areas.size ? sorted(areas).map(([n, cs]) => folder(n, cs)) : h("p", {class: "sub"}, "No notes yet.")),
    h("h2", {}, "By namespace"), h("div", {}, sorted(spaces).map(([n, cs]) => folder(n, cs))));
}

function showHome() {
  const own = C.slice(0, FULL), noted = own.filter(c => c.s), members = own.reduce((n, c) => n + Object.keys(c.n || {}).length, 0);
  show("", [h("h1", {tabindex: -1}, "What everything in H3VR2 does"),
    h("p", {}, "Every class in the game's own code, with what we know about it, for making mods with H3Lib. Search at the top, or browse by area or namespace."),
    h("p", {}, plural(FULL, "class", "classes") + ", " + noted.length.toLocaleString("en") + " of them with notes, and notes on " + plural(members, "member") + "."),
    h("h2", {}, "How sure a note is"),
    h("dl", {}, Object.keys(SURE).map(s => [h("dt", {}, badge(s)), h("dd", {}, SURE[s])])),
    h("h2", {}, "Reading a class"),
    h("p", {}, "Names and types are the game's. H3Lib's wrapper has the same names unless the page gives another one after \"in C#\". Lists, arrays and dictionaries are ", h("code", {}, "GameList"), ", ", h("code", {}, "GameArray"), " and ", h("code", {}, "GameDictionary"), " there."),
    h("p", {}, "To hear an event, use the ", h("code", {}, "Listen..."), " function next to it. To run your code when a method is called, hook ", h("code", {}, "TheClass.Methods.TheMethod"), "."),
    h("h2", {}, "Keys"),
    h("dl", {}, [["/", "search"], ["↓ ↑", "go through the results"], ["Enter", "open the first or chosen result"], ["Esc", "back to the search box, then clear it"]].map(([k, t]) => [h("dt", {}, h("code", {}, k)), h("dd", {}, t)]))]);
  scrollTo(0, 0);
}

// --- the address: #Namespace.Class, #Namespace.Class:Member, #?q=words ---
function address() {
  const raw = location.hash.slice(1);
  try { return decodeURIComponent(raw); } catch { return raw; }
}
function current() {
  const i = byKey.get(address().split(":")[0]);
  return i === undefined ? null : C[i];
}
function browsing(on) {
  document.body.classList.toggle("browsing", on);
  $("browse").setAttribute("aria-expanded", String(on));
}
let shownSearch = null;
function route() {
  const a = address();
  browsing(false);
  if (a.startsWith("?q=")) {
    const text = a.slice(3);
    if (q.value !== text) q.value = text;
    if (shownSearch !== text) { showSearch(shownSearch = text); scrollTo(0, 0); }
    markCurrent();
    return;
  }
  shownSearch = null;
  q.value = "";
  const at = a.indexOf(":"), name = at < 0 ? a : a.slice(0, at);
  let i = byKey.get(name);
  if (i === undefined) i = byShort.get(name);
  if (!a) showHome();
  else if (i >= 0) showClass(C[i], at < 0 ? "" : a.slice(at + 1));
  else { q.value = a; showSearch(a, a); }
  markCurrent();
}
addEventListener("hashchange", route);

q.addEventListener("focus", () => setTimeout(searchIndex, 0));
q.addEventListener("input", () => {
  const text = q.value.trim(), to = "#?q=" + encodeURIComponent(text);
  if (!text) { if (address().startsWith("?q=")) location.replace("#"); return; }
  browsing(false);
  const wasSearch = address().startsWith("?q=");
  showSearch(shownSearch = text);
  scrollTo(0, 0);
  if (wasSearch) location.replace(to); else location.hash = to;   // one step back leaves the search
});
addEventListener("keydown", e => {
  if (e.ctrlKey || e.metaKey || e.altKey) return;
  const typing = /^(INPUT|TEXTAREA|SELECT)$/.test(e.target.tagName);
  const results = [...main.querySelectorAll(".res a")], at = results.indexOf(document.activeElement);
  if (e.key === "/" && !typing) { e.preventDefault(); q.focus(); q.select(); }
  else if (e.key === "Escape" && document.activeElement !== q && results.length) { q.focus(); q.select(); }
  else if (e.target === q && e.key === "Enter" && results.length) { e.preventDefault(); results[0].click(); }
  else if (e.key === "ArrowDown" && results.length && (e.target === q || at >= 0)) { e.preventDefault(); (results[at + 1] || results[at]).focus(); }
  else if (e.key === "ArrowUp" && at >= 0) { e.preventDefault(); (results[at - 1] || q).focus(); }
});

$("browse").addEventListener("click", () => { browsing(!document.body.classList.contains("browsing")); scrollTo(0, 0); });
const root = document.documentElement;
const isDark = () => (root.dataset.theme || (matchMedia("(prefers-color-scheme: dark)").matches ? "dark" : "light")) === "dark";
const label = () => { $("theme").textContent = isDark() ? "Light" : "Dark"; $("theme").title = "Switch to " + (isDark() ? "light" : "dark") + " colours"; };
try { const t = localStorage.getItem("h3guide-theme"); if (t === "dark" || t === "light") root.dataset.theme = t; } catch {}
$("theme").addEventListener("click", () => {
  root.dataset.theme = isDark() ? "light" : "dark";
  try { localStorage.setItem("h3guide-theme", root.dataset.theme); } catch {}
  label();
});
matchMedia("(prefers-color-scheme: dark)").addEventListener("change", label);
label();
group();
fillNav();
route();
</script>
</body>
</html>
"""


def main():
    here = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "docs", "guide")
    args = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    args.add_argument("dump", help="h3dump.json")
    args.add_argument("--notes", default=os.path.join(here, "notes"), help="folder with the notes files")
    args.add_argument("--out", default=os.path.join(here, "index.html"), help="page to write")
    args = args.parse_args()

    gen = plan_wrappers(args.dump)
    notes = read_notes(args.notes, gen)
    guide = Guide(gen, notes)
    data = guide.data()
    # "<" would let a text end the script it is in
    text = json.dumps(data, ensure_ascii=False, separators=(",", ":")).replace("<", "\\u003c")
    out = os.path.normpath(args.out)
    os.makedirs(os.path.dirname(out) or ".", exist_ok=True)
    with open(out, "w", encoding="utf-8", newline="\n") as fh:
        fh.write(PAGE.replace("@DATA@", text))
    members = sum(len(n["members"]) for n in notes.values())
    print(f"{data['full']} classes in full, {len(data['classes']) - data['full']} by name; notes on {len(notes)} classes "
          f"and {members} members -> {out} ({os.path.getsize(out) / 1e6:.1f} MB)")


if __name__ == "__main__":
    main()
