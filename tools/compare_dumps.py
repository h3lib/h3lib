"""What changed between two versions of the game.

    python tools/compare_dumps.py <old h3dump.json> <new h3dump.json> [--all]

Prints classes, methods, fields, properties and enum values that are gone, new or different. A field that only moved is
counted, not listed: H3Lib finds fields by name. Names the C# compiler made up are left out, and so are the assemblies
H3Lib has no wrappers for, unless --all is given.
"""
import json
import sys

PREFIXES = ("Footlong", "UnityEngine", "Unity.InputSystem", "Unity.TextMeshPro")


def type_name(t):
    return t["name"] + ("&" if t.get("byref") else "")


def load(path, everything):
    classes = {}
    for c in json.load(open(path, encoding="utf-8"))["classes"]:
        if not everything and not c["asm"].startswith(PREFIXES):
            continue
        name = (c["declaring"] + "/" if c.get("declaring") else c["ns"] + "." if c["ns"] else "") + c["name"]
        if "<" not in name.replace("<Module>", ""):
            classes[c["asm"][:-4] + ": " + name] = c
    return classes


def members(c):
    """Name of each member: what it looks like, in words."""
    found = {}
    for m in c["methods"]:
        params = ", ".join(type_name(p["type"]) for p in m["params"])
        found[f"{m['name']}({params})"] = ("static " if m.get("static") else "") + type_name(m["ret"]) + ("" if m.get("code") else ", no code")
    for f in c["fields"]:
        value = f" = {f['value']}" if "value" in f else ""
        found["field " + f["name"]] = ("static " if f.get("static") else "") + type_name(f["type"]) + value
    for p in c["properties"]:
        found["property " + p["name"]] = " ".join(k for k in ("get", "set") if p.get(k))
    return {k: v for k, v in found.items() if "<" not in k.split("(")[0]}


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    everything = "--all" in sys.argv
    old, new = (load(p, everything) for p in [a for a in sys.argv[1:] if a != "--all"])
    print(f"{len(old)} classes before, {len(new)} now")
    for name in sorted(old.keys() - new.keys()):
        print("GONE", name)
    for name in sorted(new.keys() - old.keys()):
        print("NEW ", name)
    moved = 0
    for name in sorted(old.keys() & new.keys()):
        a, b = old[name], new[name]
        lines = [f"  is now a {b['kind']} from {b.get('parent')}, was a {a['kind']} from {a.get('parent')}"] if (a["kind"], a.get("parent")) != (b["kind"], b.get("parent")) else []
        if a.get("size") != b.get("size"):
            lines.append(f"  {b.get('size')} bytes, was {a.get('size')}")
        x, y = members(a), members(b)
        lines += [f"  - {k}: {x[k]}" for k in x if k not in y]
        lines += [f"  + {k}: {y[k]}" for k in y if k not in x]
        lines += [f"  * {k}: {y[k]}, was {x[k]}" for k in x if k in y and x[k] != y[k]]
        if lines:
            print(name, *lines, sep="\n")
        places = {f["name"]: f.get("offset") for f in a["fields"]}
        moved += sum(1 for f in b["fields"] if not f.get("static") and places.get(f["name"], f.get("offset")) != f.get("offset"))
    print(f"{moved} fields moved inside their class")


main()
