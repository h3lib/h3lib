"""Writes docs/functions.md: H3Lib's public functions, with the comments above them in the source.

Usage: python tools/gen_functions.py [--check]     --check only says whether the page is up to date
"""
import re
import sys
from pathlib import Path

TOP = Path(__file__).resolve().parent.parent
SRC = TOP / "csharp/H3Lib/src"
OUT = TOP / "docs/functions.md"

GROUPS = [
    ("Your mod", ["Mod", "Log", "Config", "SaveData", "SelfTest"]),
    ("Screens and messages", ["VendoApp", "VendoPage", "VendoIcon", "WristMenu", "WristPage", "GameMessage", "ModPages"]),
    ("Guns, items and Sosigs", ["GameGuns", "GameItems", "GameSosigs", "GameWeenies", "WeenieHelp", "GameContent"]),
    ("Player, controllers and world", ["GamePlayer", "Controls", "GameWorld"]),
    ("Time and waiting", ["GameLoop", "GameTask", "GameJob"]),
    ("Sounds, models and pictures", ["GameSound", "GameModel", "ModelPart", "GameMaterial", "GameTexture"]),
    ("Hooks and events", ["Hook", "HookCall", "GameEvent"]),
    ("Game objects and lists", ["GameObjects", "GameSingleton", "GameRef", "GameList", "GameDictionary", "GcHandle"]),
    ("Low level", ["VendoApps", "GameDelegate", "Il2Cpp", "Il2CppClass", "Il2CppMethod", "Il2CppField", "Il2CppObject"]),
]
# Public only because the library's own parts need them.
INTERNAL = {"MonoBridge", "MonoLayer", "HookValue", "HookedMethod", "Native", "ObjFile", "Original", "Ui", "VendoKeyboard"}
INTERNAL_TYPES = {"CModInfo", "H3ModAttribute", "ModHost"}

TYPE = re.compile(r"public (?:(?:static|sealed|abstract|unsafe|readonly|partial|ref) )*(class|struct|enum|interface|record struct|record|delegate)\b")


def signature(lines, i):
    """The declaration that starts at line i, without its body."""
    text = ""
    while True:
        text = (text + " " + lines[i].strip()).strip()
        depth, end = 0, None
        for at, c in enumerate(text):
            if c in "([":
                depth += 1
            elif c in ")]":
                depth -= 1
            elif depth == 0 and (c in "{;" or text.startswith("=>", at) or (c == "=" and text[at + 1] not in "=>")):
                end = at
                break
        if end is not None or i + 1 == len(lines) or (depth == 0 and lines[i + 1].strip().startswith(("{", "=>", "where"))):
            break
        i += 1
    head = (text if end is None else text[:end]).strip()
    if " const " in head:
        head = text.rstrip(";")
    head = re.sub(r"^public ", "", head)
    head = re.sub(r"\[[A-Z][^\]]*\] ", "", head)   # attributes
    if head.startswith("protected"):
        return head, text, i
    return re.sub(r"\b(unsafe|readonly|partial|virtual|volatile|async|(?<=^)new) ", "", head), text, i


def accessors(text, lines, i):
    """What a mod can do with a property: { get; }, { set; } or both."""
    if "{" not in text.split("=>")[0] and "=>" in text:
        return "{ get; }"
    body = text
    while body.count("{") == 0 or body.count("{") > body.count("}"):
        i += 1
        body += " " + lines[i].split("//")[0].strip()
    own = re.sub(r"\b(private|internal|protected) (get|set|init)\b", "", body)
    found = [w for w in ("get", "set") if re.search(rf"\b{w}\b\s*(;|=>|\{{)", own)]
    return "{ " + " ".join(w + ";" for w in found) + " }"


def comment_above(lines, i):
    found = []
    i -= 1
    while i >= 0 and lines[i].strip().startswith("["):
        i -= 1
    while i >= 0 and lines[i].strip().startswith("//"):
        found.insert(0, re.sub(r"^\s*// ?", "", lines[i]).rstrip())
        i -= 1
    return [] if found and re.match(r"-{3}", found[0]) else found


def types_of(path):
    lines = path.read_text(encoding="utf-8-sig").splitlines()
    found, now = [], None
    for i, line in enumerate(lines):
        if TYPE.match(line):
            head, text, _ = signature(lines, i)
            if set(re.findall(r"\w+", head)) & INTERNAL_TYPES:
                now = None
                continue
            kind = TYPE.match(line).group(1)
            if kind == "enum":
                body = " ".join(x.split("//")[0].strip() for x in lines[i:])
                head += " " + re.search(r"\{.*?\}", body).group(0)
            now = {"head": head, "kind": kind, "comment": comment_above(lines, i), "members": []}
            found.append(now)
        elif re.match(r"\S", line) and not line.startswith(("{", "}", "//", "[", "#")):
            now = None
        elif now and now["kind"] != "enum" and re.match(r"    (public|protected (virtual|abstract)) ", line) and "nint method" not in line:
            head, text, end = signature(lines, i)
            if re.search(r"\b(override|operator|implicit|explicit|GameClass)\b", head):
                continue
            is_type = TYPE.match(line.strip())
            if not is_type and "(" not in head.split("this[")[0] and not re.match(r"(static )?(const|event) ", head):
                rest = text[len("public "):]
                if "{" in text or "=>" in text or lines[end + 1].strip().startswith(("{", "=>")):
                    head += " " + accessors(rest, lines, end)
            now["members"].append((comment_above(lines, i), head, i, end))
    return found


def intro(comment):
    """The comment of a class, with its indented examples as code."""
    out, code = [], False
    for line in comment:
        if line.startswith("How: "):   # how it works inside, for who changes the library
            break
        if line.startswith("  ") or (code and not line):
            if not code:
                out += ([""] if out and out[-1] else []) + ["```csharp"]
                code = True
            out.append(line[2:] if line.startswith("  ") else "")
        else:
            if code:
                while not out[-1]:
                    out.pop()
                out += ["```", ""]
                code = False
            out.append(re.sub(r"<([^>`]*)>", r"&lt;\1&gt;", line))
    if code:
        while not out[-1]:
            out.pop()
        out.append("```")
    return out


def anchor(title):
    return re.sub(r"[^a-z0-9 -]", "", title.lower()).replace(" ", "-")


def page():
    known = {n for _, names in GROUPS for n in names} | INTERNAL
    missing = sorted({p.stem for p in SRC.glob("*.cs")} ^ known)
    if missing:
        raise SystemExit(f"put in GROUPS or INTERNAL, or take out: {', '.join(missing)}")

    index, body, count = [], [], 0
    for title, names in GROUPS:
        index.append(f"| [{title}](#{anchor(title)}) | " + ", ".join(f"[{n}](#{n.lower()})" for n in names) + " |")
        body += [f"## {title}", ""]
        for name in names:
            types = types_of(SRC / f"{name}.cs")
            body += [f"### {name}", ""]
            main = next((t for t in types if re.search(rf"\b{name}\b", t["head"])), None)
            if main and main["comment"]:
                body += intro(main["comment"]) + [""]
            body.append("```csharp")
            for at, t in enumerate(types):
                if at:
                    body.append("")
                if t is not main:
                    body += ["// " + c if c else "//" for c in t["comment"]]
                body.append(t["head"])
                last = None
                for comment, head, start, end in t["members"]:
                    if comment and last is not None:
                        body.append("")
                    body += ["    // " + c if c else "    //" for c in comment] + ["    " + head]
                    last, count = end, count + 1
            body += ["```", "", f"[Source](../csharp/H3Lib/src/{name}.cs) · [Top](#functions)", ""]
    top = f"""# Functions

Everything H3Lib gives a mod, about {count // 10 * 10} functions and properties, with the comments from its source. New here? Start with
[the guide for beginners](learn/README.md). For code you can copy, see the [recipes](guide/recipes.md).

Most functions work only once the game is running and on Unity's thread: in a button, a hook or anything from `GameLoop`. The
comments say which ones you can also call from `OnLoad`. Names such as `FirearmBase` and `Sosig` are the
[game's own classes](guide/README.md).

<!-- Made by tools/gen_functions.py from csharp/H3Lib/src. Don't edit it by hand. -->

| | |
|---|---|
""" + "\n".join(index) + "\n\n"
    return top + "\n".join(body).rstrip() + "\n", count


text, count = page()
if "--check" in sys.argv:
    same = OUT.exists() and OUT.read_text(encoding="utf-8") == text
    print("up to date" if same else "docs/functions.md is old: run python tools/gen_functions.py")
    sys.exit(not same)
OUT.write_text(text, encoding="utf-8", newline="\n")
print(f"{OUT.relative_to(TOP)}: {count} functions and properties")
