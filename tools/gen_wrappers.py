"""Generates H3Lib's typed C# wrappers from the h3dump.json the H3Dump mod writes.

Usage: python tools/gen_wrappers.py metadata/h3dump.json csharp/H3Lib/generated [assembly prefix ...]
       (default prefixes: Footlong (Footlong*.dll and FootlongAI.dll), UnityEngine (Unity's
       engine modules) and Unity.InputSystem (the new input system))

For each class of those assemblies (not generic, not compiler-generated) it writes a C# class in
namespace H3Game.<game namespace>, nested classes flattened as Outer_Inner:
  - a wrapper class deriving from its game parent's wrapper (H3Lib.Unity's hand-written structs
    for the Unity math types, H3Lib.Il2CppObject at the top);
  - properties for the game's properties and fields, methods for its methods. Calls go through
    il2cpp_runtime_invoke (game exceptions become Il2CppException) and virtual methods are resolved
    on the object first, so overrides run;
  - Methods.<name>: the Il2CppMethod of each method, for Hook.Install;
  - Listen<name> for each event and delegate field whose parameters we can read (H3Lib.GameEvent);
  - C# enums for the game's enums.
  - C# structs for the game's structs, with the game's exact field offsets and size, and their own
    properties and methods. Structs of other assemblies are written too when a member uses them.
It also writes H3Lib.Hooks.g.cs, the repetitive part of Hook.Before and Hook.After (H3Lib.HookedMethod).
By-ref parameters (ref and out alike, il2cpp doesn't tell them apart) are C# ref parameters.
Members whose types the wrappers can't express (pointers, generic structs, generic parameters,
by-ref returns) are left out; the counts are printed.

Types: primitives and enums as themselves, string as string, Vector3 & co as H3Lib.Unity structs,
wrapped classes as their wrapper, arrays, List, Dictionary and HashSet as H3Lib.GameArray, GameList,
GameDictionary and GameSet, ExternalReference<T> as H3Lib.GameRef<T>, any other object as nint.
"""

import json
import keyword
import os
import re
import sys
from collections import defaultdict

CS_KEYWORDS = set("""abstract as base bool break byte case catch char checked class const continue decimal
default delegate do double else enum event explicit extern false finally fixed float for foreach goto if
implicit in int interface internal is lock long namespace new null object operator out override params
private protected public readonly ref return sbyte sealed short sizeof stackalloc static string struct
switch this throw true try typeof uint ulong unchecked unsafe ushort using virtual void volatile while""".split())

PRIMS = {2: "bool", 3: "char", 4: "sbyte", 5: "byte", 6: "short", 7: "ushort", 8: "int", 9: "uint",
         10: "long", 11: "ulong", 12: "float", 13: "double", 24: "nint", 25: "nuint"}
PRIM_BY_NAME = {"System.Boolean": "bool", "System.Char": "char", "System.SByte": "sbyte", "System.Byte": "byte",
                "System.Int16": "short", "System.UInt16": "ushort", "System.Int32": "int", "System.UInt32": "uint",
                "System.Int64": "long", "System.UInt64": "ulong", "System.Single": "float", "System.Double": "double",
                "System.IntPtr": "nint", "System.UIntPtr": "nuint"}
ENUM_BITS = {"sbyte": 8, "byte": 8, "short": 16, "ushort": 16, "int": 32, "uint": 32, "long": 64, "ulong": 64}

# Unity's math structs: hand-written in H3Lib.Unity, used as types and bases, not generated.
STRUCTS = {
    "UnityEngine.Vector3": "global::H3Lib.Unity.Vector3",
    "UnityEngine.Vector2": "global::H3Lib.Unity.Vector2",
    "UnityEngine.Quaternion": "global::H3Lib.Unity.Quaternion",
    "UnityEngine.Color": "global::H3Lib.Unity.Color",
    "UnityEngine.Color32": "global::H3Lib.Unity.Color32",
    "UnityEngine.Rect": "global::H3Lib.Unity.Rect",
}
# Generic types that are structs; the dump leaves out the .NET base library, so name them here.
# Structs with the same fields as the plain ExternalReference: H3Lib.GameRef<T>, or the plain one if T has no wrapper.
NULLABLE = "System.Nullable<"
UNITY_EVENT = "UnityEngine.Events.UnityEvent"
# Classes made from a UnityEvent with parameters: the dump doesn't say which. Checked in the game when used.
UNITY_EVENTS = {"Footlong.EventTracker/ParameterEvent": "<Footlong.EventTracker.EventType,System.Object,System.Object[]>"}
AUTO = re.compile(r"^<(\w+)>k__BackingField$")   # the field behind "public Action X { get; set; }"
REFERENCE = "Footlong.Content.ExternalReference<"
COLLECTIONS = {"System.Collections.Generic.List<": "GameList", "System.Collections.Generic.HashSet<": "GameSet",
               "System.Collections.Generic.Dictionary<": "GameDictionary"}
VALUETYPE_GENERICS = re.compile(r"^(System\.(Nullable|ValueTuple|Span|ReadOnlySpan|Memory|ReadOnlyMemory|ArraySegment)`|"
                                r"System\.Collections\.Generic\.(KeyValuePair|List`1/Enumerator|Dictionary`2/Enumerator)|"
                                r"Unity\.Collections\.|Unity\.Entities\.|Unity\.Mathematics\.)")


def ident(name):
    s = re.sub(r"[^0-9A-Za-z_]", "_", name)
    if not s or s[0].isdigit():
        s = "_" + s
    return "@" + s if s in CS_KEYWORDS else s


def cs_string(s):
    return '"' + s.replace("\\", "\\\\").replace('"', '\\"') + '"'


# --- Hook.Before and Hook.After ----------------------------------------------------------------------

# How many methods one mod can hook with them, by where arm64 returns the result: x0 and x1 (also for
# methods that return nothing), d0 to d3, or memory the caller made room in. The last needs its own
# functions for each size, because the compiler must write exactly that many bytes.
WHOLE_SLOTS, FLOAT_SLOTS, LARGE_SLOTS = 160, 48, 4
LARGE_SIZES = [20, 24, 28, 32, 36, 40, 44, 48, 52, 56, 60, 64, 68, 72, 80, 88, 92, 96, 108, 112, 120, 128, 136, 144]
STACK_WORDS = 8     # arguments that don't fit in registers
LISTENER_PARAMS = 14


def hooks_source():
    regs = [f"nint x{i}" for i in range(8)] + [f"double d{i}" for i in range(8)] + [f"nint s{i}" for i in range(STACK_WORDS)]
    params, names = ", ".join(regs), ", ".join(r.split()[1] for r in regs)
    types = ", ".join(r.split()[0] for r in regs)
    slots = len(LARGE_SIZES) * LARGE_SLOTS
    out = ["// Generated by tools/gen_wrappers.py. Do not edit.",
           "#nullable enable",
           "using System;",
           "using System.Diagnostics.CodeAnalysis;",
           "using System.Runtime.InteropServices;",
           f"using unsafe WholeStub = delegate* unmanaged<{types}, H3Lib.HookStubs.InWhole>;",
           f"using unsafe FloatStub = delegate* unmanaged<{types}, H3Lib.HookStubs.InFloats>;"]
    out += [f"using unsafe LargeStub{n} = delegate* unmanaged<{types}, H3Lib.HookStubs.Large{n}>;" for n in LARGE_SIZES]
    out += ["", "namespace H3Lib;", "",
            "public static unsafe partial class Hook", "{"]
    for n in range(LISTENER_PARAMS + 1):
        letters = [chr(ord("A") + i) for i in range(n)]
        generic = "<" + ", ".join(f"[DynamicallyAccessedMembers(HookedMethod.Constructors)] {a}" for a in letters) + ">" if n else ""
        action = "Action" + (f"<{', '.join(letters)}>" if n else "")
        call = f"<{', '.join(letters)}>" if n else ""
        for name, before, what in (("Before", "true", "before the game's method runs"), ("After", "false", "after the game's method has run")):
            out.append(f"    /// <summary>Calls your function {what}, with the object it runs on (unless it is static) and as many of its parameters as you want.</summary>")
            out.append(f"    public static HookListener {name}{generic}(Il2CppMethod method, {action} listener) => Listen{call}(method, {before}, listener);")
        out += [f"    static HookListener Listen{generic}(Il2CppMethod method, bool before, {action} listener)", "    {",
                "        var values = new HookValues(HookedMethod.Of(method));"]
        out += [f"        HookPart<{a}> {a.lower()} = values.Next<{a}>();" for a in letters]
        reads = ", ".join(f"{a.lower()}.Read(__f)" for a in letters)
        out += [f"        return values.Method.Add(before, __f => listener({reads}));", "    }", ""]
    out += ["}", "",
            "// Functions the game can call, one for each method hooked with Hook.Before or Hook.After. They pass on every",
            "// register and stack place that arguments can be in, and their own number.",
            "static unsafe class HookStubs", "{",
            f"    public const int WholeSlots = {WHOLE_SLOTS}, FloatSlots = {FLOAT_SLOTS}, LargeSlots = {slots}, SlotsPerSize = {LARGE_SLOTS}, StackWords = {STACK_WORDS};",
            f"    public static ReadOnlySpan<int> LargeSizes => [{', '.join(map(str, LARGE_SIZES))}];", "",
            "    public struct InWhole { public nint A, B; }",
            "    public struct InFloats { public double A, B, C, D; }"]
    out += [f"    public struct Large{n} {{ public fixed int Bytes[{n // 4}]; }}" for n in LARGE_SIZES]
    out += ["", "    static nint At(WholeStub f) => (nint)f;", "    static nint At(FloatStub f) => (nint)f;"]
    out += [f"    static nint At{n}(LargeStub{n} f) => (nint)f;" for n in LARGE_SIZES]
    for kind, count, result in (("Whole", WHOLE_SLOTS, "InWhole"), ("Float", FLOAT_SLOTS, "InFloats")):
        out += ["", f"    public static nint {kind}(int slot) => slot switch", "    {"]
        out += [f"        {i} => At(&{kind[0]}{i})," for i in range(count)]
        out += ["        _ => 0,", "    };", ""]
        out += [f"    [UnmanagedCallersOnly] static {result} {kind[0]}{i}({params}) => HookedMethod.{kind}({names}, {i});" for i in range(count)]
    out += ["", "    public static nint Large(int slot) => slot switch", "    {"]
    stubs = [(i * LARGE_SLOTS + j, n) for i, n in enumerate(LARGE_SIZES) for j in range(LARGE_SLOTS)]
    out += [f"        {i} => At{n}(&L{i})," for i, n in stubs]
    out += ["        _ => 0,", "    };", ""]
    out += [f"    [UnmanagedCallersOnly] static Large{n} L{i}({params}) {{ Large{n} r = default; HookedMethod.Large({names}, {i}, &r); return r; }}" for i, n in stubs]
    out += ["}", ""]
    return "\n".join(out)


class Gen:
    def __init__(self, dump, prefixes):
        self.game = dump["game"]
        self.classes = {}
        for c in dump["classes"]:
            self.classes[self.key(c)] = c
        self.prefixes = prefixes
        self.skipped = defaultdict(int)
        self.event_count = 0
        self.items = {}      # C# type of an array or list -> how its items are stored (a GameItem)
        self.wrap = {}       # game full name -> C# full type name (wrapper classes)
        self.enums = {}      # game full name -> C# full type name
        self.cs_name = {}    # game full name -> (C# namespace, C# simple name)
        self.structs = {}    # game full name -> C# full type name (generated structs)
        # by-ref types carry only il2cpp's dotted name ("Outer.Inner&"): find the class by it
        self.by_dotted = {}
        for k, c in self.classes.items():
            if not c.get("generic"):
                self.by_dotted.setdefault(k.replace("/", "."), k)
        self.plan()

    @staticmethod
    def key(c):
        if "declaring" in c:
            return c["declaring"] + "/" + c["name"]
        return (c["ns"] + "." + c["name"]) if c["ns"] else c["name"]

    def root(self, c):
        while "declaring" in c:
            c = self.classes.get(c["declaring"])
            if c is None:
                return None
        return c

    def wanted(self, c):
        if not any(c["asm"].startswith(p) for p in self.prefixes):
            return False
        return c["kind"] in ("class", "enum", "struct") and self.nameable(c)

    def nameable(self, c):
        """Not generic, not compiler-generated, and neither is any class around it."""
        k = c
        while True:
            if "<" in k["name"] or "`" in k["name"] or k.get("generic"):
                return False
            if "declaring" not in k:
                return True
            k = self.classes.get(k["declaring"])
            if k is None:
                return False

    def struct_refs(self, c):
        """Keys of the structs c's members use (only fields for structs of other assemblies)."""
        types = [f["type"] for f in c["fields"] if not (f.get("static") and not self.wanted(c))]
        if self.wanted(c):
            for m in c["methods"]:
                types.append(m["ret"])
                types += [p["type"] for p in m["params"]]
        for t in types:
            inside = self.items_of(t["name"].rstrip("&"))
            for k in [self.by_dotted.get(n) for n in self.innermost(t["name"])] if inside else [self.class_key(t)]:
                sc = self.classes.get(k) if k else None
                if sc is not None and sc["kind"] == "struct" and k not in STRUCTS and self.nameable(sc):
                    yield k

    @staticmethod
    def items_of(name):
        """The H3Lib class for an array, List, Dictionary or HashSet type and the game's names of its
        items, or None."""
        if name.endswith("[]"):
            return "GameArray", [name[:-2]]
        for start, wrapper in COLLECTIONS.items():
            if name.startswith(start) and name.endswith(">"):
                return wrapper, Gen.split_generic(name[len(start):-1])
        return None

    @staticmethod
    def split_generic(inside):
        parts, depth = [""], 0
        for ch in inside:
            depth += (ch in "<[") - (ch in ">]")
            if ch == "," and depth == 0:
                parts.append("")
            else:
                parts[-1] += ch
        return [p.strip() for p in parts]

    def innermost(self, name):
        """The names of the items, of their items if they are collections too, and so on."""
        found = self.items_of(name.rstrip("&"))
        return [i for n in found[1] for i in self.innermost(n)] if found else [name.rstrip("&")]

    def class_key(self, t):
        if t.get("byref"):
            return self.by_dotted.get(t.get("name", "").rstrip("&"))
        return t.get("class")

    def plan(self):
        wanted = [c for c in self.classes.values() if self.wanted(c) and self.key(c) not in STRUCTS]
        have = {self.key(c) for c in wanted}
        todo = list(wanted)
        while todo:   # structs from other assemblies, and the structs inside those
            for k in self.struct_refs(todo.pop()):
                if k not in have:
                    have.add(k)
                    wanted.append(self.classes[k])
                    todo.append(self.classes[k])
        self.planned = wanted
        namespaces = set()
        for c in wanted:
            ns = self.root(c)["ns"]
            namespaces.add("H3Game" + ("." + ns if ns else ""))
        # every prefix of a namespace is a namespace too
        for ns in list(namespaces):
            parts = ns.split(".")
            for i in range(1, len(parts)):
                namespaces.add(".".join(parts[:i]))
        taken = set()
        for c in sorted(wanted, key=self.key):
            k = self.key(c)
            parts = k.split("/")
            ns = self.root(c)["ns"]
            cns = "H3Game" + ("." + ns if ns else "")
            simple = "_".join(ident(p.split(".")[-1] if i == 0 else p).lstrip("@") for i, p in enumerate(parts))
            simple = ident(simple)
            full = cns + "." + simple.lstrip("@")
            while full in namespaces or full in taken:
                simple += "_"
                full = cns + "." + simple.lstrip("@")
            taken.add(full)
            self.cs_name[k] = (cns, simple)
            target = {"enum": self.enums, "struct": self.structs}.get(c["kind"], self.wrap)
            target[k] = "global::" + full

    # --- types -------------------------------------------------------------------------------

    def enum_prim(self, cls):
        c = self.classes.get(cls)
        if c and c["kind"] == "enum":
            return PRIM_BY_NAME.get(c.get("enumBase", "System.Int32"), "int")
        return None

    def collection(self, name):
        """The C# type of an array, list, dictionary or set, or None if we don't know how its items are stored."""
        found = self.items_of(name)
        if found is None:
            return None
        wrapper, names = found
        items = [self.item(n) for n in names]
        if None in items:
            return None
        if wrapper == "GameDictionary" and items[0][0].endswith("?"):   # keys are never null
            items[0] = (items[0][0][:-1], items[0][1] + "!")
        full = f"global::H3Lib.{wrapper}<{', '.join(tt for tt, _ in items)}>"
        self.items[full] = ", ".join("global::H3Lib.GameItem." + how for _, how in items)
        return full + "?"

    def item(self, name):
        """(C# type, which GameItem) for the items of a collection, or None."""
        if name in PRIM_BY_NAME:
            return PRIM_BY_NAME[name], f"Value<{PRIM_BY_NAME[name]}>()"
        if name == "System.String":
            return "string?", "String"
        if name == "System.Object":
            return "nint", "Pointer"
        if self.items_of(name) is not None:
            tt = self.collection(name)
            return tt and (tt, f"Object(__p => {self.from_expr(tt, '__p')})")
        if name.startswith(REFERENCE):
            tt = self.reference(name)
            return tt and (tt, f"Struct<{tt}>()")
        k = self.by_dotted.get(name)
        c = self.classes.get(k) if k else None
        if c is None:
            return None
        m = self.map_type({"name": name, "class": k, "kind": 17 if c["kind"] in ("struct", "enum") else 18})
        if m is None:
            return None
        tt, how = m
        if how == "wrap":
            return tt, f"Object({tt.rstrip('?')}.From)"
        if how == "ptr":
            return tt, "Pointer"
        return tt, f"{'Struct' if self.has_objects(k) else 'Value'}<{tt}>()"

    def reference(self, name):
        plain = self.structs.get(REFERENCE[:-1])
        if plain is None or not name.endswith(">"):
            return None
        wrapper = self.wrap.get(self.by_dotted.get(name[len(REFERENCE):-1]))
        return f"global::H3Lib.GameRef<{wrapper}>" if wrapper else plain

    def nullable(self, name):
        """The C# type of a value that may be missing, such as int?, or None."""
        found = self.item(name[len(NULLABLE):-1]) if name.endswith(">") else None
        return found[0] + "?" if found and found[1].startswith(("Value<", "Struct<")) else None

    # --- events --------------------------------------------------------------------------------

    def unity_event(self, t):
        """The parameters of a UnityEvent as "<A,B>", "" without any, or None if it isn't one."""
        if t["name"].startswith(UNITY_EVENT + "<"):
            return t["name"][len(UNITY_EVENT):]
        k = t.get("class")
        while k:
            if k in UNITY_EVENTS or k == UNITY_EVENT:
                return UNITY_EVENTS.get(k, "")
            k = self.classes[k].get("parent") if k in self.classes else None
        return None

    def event_values(self, name):
        """[(C# type, C# reading it from EventValues v)] for a delegate type that returns nothing, or None."""
        if name == "System.Action":
            return []
        if name.startswith("System.Action<") and name.endswith(">"):
            params = self.split_generic(name[len("System.Action<"):-1])
        else:
            c = self.classes.get(self.by_dotted.get(name))
            if c is None or c.get("parent") != "System.MulticastDelegate":
                return None
            invoke = next((m for m in c["methods"] if m["name"] == "Invoke"), None)
            if invoke is None or invoke["ret"]["kind"] != 1:
                return None
            params = [p["type"]["name"] for p in invoke["params"]]
        out, whole, floating = [], 0, 0
        for p in params:
            item = self.item(p.rstrip("&"))
            if item is None:
                return None
            tt, how = item
            if p.endswith("&"):
                if not how.startswith(("Value<", "Struct<")):
                    return None
                whole += 1
                out.append((f"global::H3Lib.Changeable<{tt}>", f"v.Changeable<{tt}>()"))
                continue
            if tt == "double":
                floating += 1
                out.append((tt, "v.Double()"))
                continue
            size, floats = 8, 0
            if tt == "float":
                floats = 1
            elif p.startswith(REFERENCE):
                size = 32
            elif not (how.startswith("Object(") or how in ("String", "Pointer") or p in PRIM_BY_NAME):
                c = self.classes.get(self.by_dotted.get(p))
                if c["kind"] == "struct":
                    size, floats = c["size"], self.float_count(c)
                    if floats is None or (floats and floats * 4 != size):
                        return None
            if 1 <= floats <= 4:
                call = "Floats"
                floating += floats
            elif size > 16:
                call = "Pointed"
                whole += 1
            else:
                call = "Whole"
                whole += (size + 7) // 8
            out.append((tt, f"v.{call}(global::H3Lib.GameItem.{how})"))
        return out if whole <= 7 and floating <= 8 else None

    def event_signature(self, name):
        """The delegate type as GameEvent.Signature gives it, to notice when a game update changes it."""
        if "<" in name:
            return name
        c = self.classes.get(self.by_dotted.get(name))
        invoke = next((m for m in c["methods"] if m["name"] == "Invoke"), None) if c else None
        return f"{name}({', '.join(p['type']['name'] for p in invoke['params']) if invoke else ''})"

    def float_count(self, c):
        """How many floats a struct consists of, 0 if it has anything else in it, None if unknown."""
        n = 0
        for f in c["fields"]:
            if f.get("static") or f.get("literal"):
                continue
            if f["type"]["kind"] == 12:
                n += 1
            elif f["type"]["kind"] == 17 and self.enum_prim(f["type"].get("class")) is None:
                inner = self.classes.get(f["type"].get("class"))
                part = self.float_count(inner) if inner else None
                if not part:
                    return part if c["size"] <= 16 else 0
                n += part
            elif f["type"]["kind"] == 13:
                return None if c["size"] <= 32 else 0
            else:
                return 0
        return n

    def has_objects(self, k):
        """Whether a struct has objects in it, or something we don't know."""
        c = self.classes.get(k)
        if c is None:
            return True
        if c["kind"] == "enum" or k in STRUCTS:
            return False
        for f in c["fields"]:
            if f.get("static") or f.get("literal") or f["type"]["kind"] in PRIMS:
                continue
            if f["type"]["kind"] != 17 or self.has_objects(f["type"].get("class")):
                return True
        return False

    def from_expr(self, tt, ptr):
        """C# wrapping the pointer as the class, array or list type tt (which ends in ?)."""
        full = tt[:-1]
        return f"{full}.From({ptr}, {self.items[full]})" if full in self.items else f"{full}.From({ptr})"

    def map_type(self, t, allow_void=False):
        """(C# type, how) or None. how: void prim enum struct string wrap ptr"""
        if t.get("byref"):
            return None
        k = t.get("kind")
        if k == 1:
            return ("void", "void") if allow_void else None
        if k in PRIMS:
            return PRIMS[k], "prim"
        if k == 14:
            return "string", "string"
        cls = t.get("class")
        if k == 29 or (k == 21 and t["name"].startswith(tuple(COLLECTIONS))):
            tt = self.collection(t["name"])
            return (tt, "wrap") if tt else ("nint", "ptr")
        if k == 21 and t["name"].startswith(NULLABLE):
            tt = self.nullable(t["name"])
            return (tt, "nullable") if tt else None
        if k == 21 and t["name"].startswith(REFERENCE):
            tt = self.reference(t["name"])
            return (tt, "struct") if tt else None
        if k == 17:
            if cls in self.enums:
                return self.enums[cls], "enum"
            p = self.enum_prim(cls)
            if p:
                return p, "prim"
            if cls in STRUCTS:
                return STRUCTS[cls], "struct"
            if cls in self.structs:
                return self.structs[cls], "struct"
            return None
        if k in (18, 28, 29, 20):
            if cls in self.wrap:
                return self.wrap[cls] + "?", "wrap"
            return "nint", "ptr"
        if k == 21:
            c = self.classes.get(cls) if cls else None
            if c is not None:
                return ("nint", "ptr") if c["kind"] in ("class", "interface") else None
            if cls is None or VALUETYPE_GENERICS.match(cls):
                return None
            return "nint", "ptr"
        return None

    def map_param(self, t):
        """(C# type, how, by-ref) or None."""
        if not t.get("byref"):
            m = self.map_type(t)
            return m and (m[0], m[1], False)
        inner = {"name": t["name"].rstrip("&"), "kind": t["kind"]}
        if inner["kind"] in (17, 18):
            inner["class"] = self.by_dotted.get(inner["name"])
            if inner["class"] is None and inner["kind"] == 17:
                return None
        elif inner["kind"] == 21:
            # Without the class, only generics known to be classes: a struct would need its size.
            if not re.match(r"^System\.(Collections\.Generic\.(List|Dictionary|HashSet|Queue|Stack|IEnumerable|IList)|Action|Func)<", inner["name"]) \
                    or not inner["name"].endswith(">"):
                return None
            m = self.map_type(inner)
            return (m[0], m[1], True) if m and m[1] == "wrap" else ("nint", "ptr", True)
        m = self.map_type(inner)
        return m and (m[0], m[1], True)

    def base_of(self, c):
        p = c.get("parent")
        while p:
            if p in self.wrap:
                return self.wrap[p]
            pc = self.classes.get(p)
            if pc is None:
                break
            p = pc.get("parent")
        return "global::H3Lib.Il2CppObject"

    # One of the game's managers: Player : Singleton<Player>. The wrapper gets the I that C# would have.
    def is_singleton(self, c):
        return not c.get("generic") and c.get("parent") in ("Footlong.Singleton`1", "Footlong.SingletonWithSaveData`2")

    def lookup_expr(self, c):
        k = self.key(c)
        parts = k.split("/")
        r = self.root(c)
        expr = f"global::H3Lib.Il2CppClass.Find({cs_string(r['ns'])}, {cs_string(r['name'])})"
        for p in parts[1:]:
            expr += f".Nested({cs_string(p)})"
        return expr

    # --- emit --------------------------------------------------------------------------------

    def emit_enum(self, c, out):
        _, simple = self.cs_name[self.key(c)]
        base = PRIM_BY_NAME.get(c.get("enumBase", "System.Int32"), "int")
        if base not in ENUM_BITS:   # char, nint: not allowed as a C# enum's underlying type
            base = "ushort" if base == "char" else "long"
        bits = ENUM_BITS.get(base, 32)
        unsigned = base in ("byte", "ushort", "uint", "ulong")
        out.append(f"public enum {simple} : {base}\n{{")
        seen = set()
        for f in c["fields"]:
            if not f.get("literal") or "value" not in f:
                continue
            v = f["value"] & ((1 << bits) - 1)
            if not unsigned and v >= 1 << (bits - 1):
                v -= 1 << bits
            n = ident(f["name"])
            if n in seen:
                continue
            seen.add(n)
            out.append(f"    {n} = {v},")
        out.append("}\n")

    def call_body(self, mref, m, params, ret, self_expr, indent):
        """C# statements calling the method through runtime_invoke. params: [(cs name, (type, how, by-ref))].
        self_expr: "0" (static), "Ptr" (class), or "&this" (struct: il2cpp takes a pointer to the value)."""
        pre, fixed, lines, post = [], [], [], []
        n = len(params)
        args = "null"
        if n:
            lines.append(f"nint* __a = stackalloc nint[{n}];")
            for i, (pn, (pt, how, byref)) in enumerate(params):
                if byref:
                    # By-ref arguments: a pointer to the value, or to a slot holding the object pointer.
                    if how in ("prim", "enum", "struct"):
                        fixed.append(f"fixed ({pt}* __p{i} = &{pn})")
                        lines.append(f"__a[{i}] = (nint)__p{i};")
                    elif how == "ptr":
                        fixed.append(f"fixed (nint* __p{i} = &{pn})")
                        lines.append(f"__a[{i}] = (nint)__p{i};")
                    elif how == "wrap":
                        lines.append(f"nint __v{i} = (nint){pn};")
                        lines.append(f"__a[{i}] = (nint)(&__v{i});")
                        post.append(f"{pn} = {self.from_expr(pt, f'__v{i}')};")
                    else:
                        lines.append(f"nint __v{i} = {pn} == null ? 0 : global::H3Lib.Il2Cpp.String({pn}), __o{i} = __v{i};")
                        lines.append(f"__a[{i}] = (nint)(&__v{i});")
                        post.append(f"if (__v{i} != __o{i}) {pn} = global::H3Lib.Il2Cpp.ToManaged(__v{i})!;")
                elif how in ("prim", "enum", "struct", "nullable"):
                    lines.append(f"__a[{i}] = (nint)(&{pn});")
                elif how == "string":
                    lines.append(f"__a[{i}] = {pn} == null ? 0 : global::H3Lib.Il2Cpp.String({pn});")
                elif how == "wrap":
                    lines.append(f"__a[{i}] = (nint){pn};")
                else:
                    lines.append(f"__a[{i}] = {pn};")
            args = "__a"
        if self_expr == "&this":
            _, simple = self.cs_name[self.current]
            fixed.append(f"fixed ({simple}* __s = &this)")
            self_expr = "(nint)__s"
        target = mref if (self_expr != "Ptr" or not m.get("virtual")) else f"{mref}.ForObject(Ptr)"
        call = f"{target}.InvokeRaw({self_expr}, {args})"
        rt, how = ret
        if how == "void":
            lines.append(call + ";")
            lines += post
        else:
            lines.append(f"nint __r = {call};")
            lines += post
            if how in ("prim", "enum", "struct"):
                lines.append(f"return __r == 0 ? default : *({rt}*)global::H3Lib.Il2Cpp.Unbox(__r);")
            elif how == "nullable":   # the game gives the value alone, or nothing
                lines.append(f"return __r == 0 ? null : *({rt[:-1]}*)global::H3Lib.Il2Cpp.Unbox(__r);")
            elif how == "string":
                lines.append("return global::H3Lib.Il2Cpp.ToManaged(__r);")
            elif how == "wrap":
                lines.append(f"return {self.from_expr(rt, '__r')};")
            else:
                lines.append("return __r;")
        if fixed:
            lines = fixed + ["{"] + ["    " + l for l in lines] + ["}"]
        return [indent + l for l in lines]

    def emit_class(self, c, out):
        k = self.current = self.key(c)
        is_struct = c["kind"] == "struct"
        inst = "&this" if is_struct else "Ptr"
        _, simple = self.cs_name[k]
        base = None if is_struct else self.base_of(c)
        is_new = "" if is_struct or base == "global::H3Lib.Il2CppObject" else "new "
        abstract = ""
        out.append(f"// {k} ({c['asm']})")
        if is_struct:
            out.append(f"[global::System.Runtime.InteropServices.StructLayout(global::System.Runtime.InteropServices.LayoutKind.Explicit, Size = {c['size']})]")
            out.append(f"public unsafe partial struct {simple}\n{{")
        else:
            out.append(f"public unsafe partial class {simple} : {base}, global::H3Lib.IWrapper<{simple}>\n{{")
            out.append(f"    public {simple}(nint ptr) : base(ptr) {{ }}")
            out.append(f"    public static {is_new}{simple}? From(nint p) => p == 0 ? null : new {simple}(p);")
        out.append(f"    static class M {{ public static readonly global::H3Lib.Il2CppClass Class = {self.lookup_expr(c)}; }}")
        out.append(f"    public static {is_new}global::H3Lib.Il2CppClass GameClass => M.Class;")
        singleton = not is_struct and self.is_singleton(c)
        if singleton:
            out.append(f"    public static {simple}? I => global::H3Lib.GameSingleton<{simple}>.Get();")

        used = {simple.lstrip("@"), "Ptr", "Class", "GameClass", "From", "Equals", "GetHashCode", "ToString", "M", "Methods",
                "GetType", "MemberwiseClone", "Finalize"}
        if singleton:
            used.add("I")
        lookups = []   # lines defining lazy statics
        members = []
        hooks = []

        # A struct's own fields first, so they keep their names. Object fields are stored as the game's
        # pointer and read through a property.
        if is_struct:
            for f in c["fields"]:
                if f.get("literal") or f.get("static"):
                    continue
                t = self.map_type(f["type"])
                off = f["offset"] - 16   # il2cpp counts the object header
                auto = re.match(r"^<(\w+)>k__BackingField$", f["name"])
                name = ident(auto.group(1) + "_field" if auto else f["name"])
                if t is None or ("<" in f["name"] and not auto):
                    self.skipped["struct field (its bytes are kept)"] += 1
                    continue
                if name.lstrip("@") in used:
                    name = ident("f_" + name.lstrip("@"))
                used.add(name.lstrip("@"))
                at = f"    [global::System.Runtime.InteropServices.FieldOffset({off})] "
                tt, how = t
                if how in ("wrap", "string"):
                    raw = "__" + name.lstrip("@")
                    out.append(f"{at}public nint {raw};")
                    if how == "wrap":
                        g, st_ = self.from_expr(tt, raw), f"{raw} = (nint)value"
                    else:
                        tt, g, st_ = "string?", f"global::H3Lib.Il2Cpp.ToManaged({raw})", f"{raw} = value == null ? 0 : global::H3Lib.Il2Cpp.String(value)"
                    out.append(f"    public {tt} {name} {{ get => {g}; set => {st_}; }}")
                else:
                    out.append(f"{at}public {tt} {name};")

        methods = [m for m in c["methods"]]
        by_name = defaultdict(list)
        for m in methods:
            by_name[m["name"]].append(m)

        def method_ref(m):
            idx = len(lookups)
            types = "".join(", " + cs_string(p["type"]["name"]) for p in m["params"])
            lookups.append(f"    static global::H3Lib.Il2CppMethod __m{idx};")
            lookups.append(f"    static global::H3Lib.Il2CppMethod _m{idx} => __m{idx}.IsNull ? (__m{idx} = M.Class.Method({cs_string(m['name'])}{types})) : __m{idx};")
            return f"_m{idx}"

        consumed = set()
        # properties
        for p in c.get("properties", []):
            getter = next((m for m in by_name.get(p.get("get", ""), []) if not m["params"]), None) if p.get("get") else None
            setter = next((m for m in by_name.get(p.get("set", ""), []) if len(m["params"]) == 1), None) if p.get("set") else None
            if getter is None and setter is None:
                continue
            if (getter and getter.get("generic")) or (setter and setter.get("generic")):
                continue
            if is_struct and (getter or setter).get("virtual"):
                continue
            t = self.map_type(getter["ret"]) if getter else self.map_type(setter["params"][0]["type"])
            if t is None or (setter and getter and self.map_type(setter["params"][0]["type"]) != t):
                self.skipped["property"] += 1
                continue
            name = ident(p["name"])
            if name.lstrip("@") in used:
                name += "_"
            used.add(name.lstrip("@"))
            is_static = (getter or setter).get("static", False)
            st = "static " if is_static else ""
            members.append(f"    public {st}{t[0]} {name}\n    {{")
            if getter:
                consumed.add(id(getter))
                ref = method_ref(getter)
                members.append("        get\n        {")
                members += self.call_body(ref, getter, [], t, "0" if is_static else inst, "            ")
                members.append("        }")
            if setter:
                consumed.add(id(setter))
                ref = method_ref(setter)
                members.append("        set\n        {")
                members += self.call_body(ref, setter, [("value", (*t, False))], ("void", "void"), "0" if is_static else inst, "            ")
                members.append("        }")
            members.append("    }")

        # methods
        sigs = set()
        method_names = defaultdict(int)
        for m in methods:
            if id(m) in consumed or m.get("generic") or m["name"].startswith(".") or "<" in m["name"] \
                    or m["name"].startswith("op_") or "." in m["name"]:
                continue
            if is_struct and m.get("virtual"):   # Equals, GetHashCode, ToString, interface methods
                continue
            ret = self.map_type(m["ret"], allow_void=True)
            ps = [self.map_param(p["type"]) for p in m["params"]]
            if ret is None or any(p is None for p in ps):
                self.skipped["method"] += 1
                continue
            name = ident(m["name"])
            if name.lstrip("@") in used and name.lstrip("@") not in method_names:
                name += "_"
            sig = (name, tuple((p[0].rstrip("?"), p[2]) for p in ps), m.get("static", False))
            if sig in sigs:
                continue
            sigs.add(sig)
            method_names[name.lstrip("@")] += 1
            used.add(name.lstrip("@"))
            pnames, seen = [], set()
            for p in m["params"]:
                pn = ident(p["name"] or "arg")
                while pn in seen or pn.lstrip("@").startswith("__"):
                    pn += "_"
                seen.add(pn)
                pnames.append(pn)
            ref = method_ref(m)
            is_static = m.get("static", False)
            st = "static " if is_static else ""
            plist = ", ".join(f"{'ref ' if p[2] else ''}{p[0]} {n}" for p, n in zip(ps, pnames))
            members.append(f"    public {st}{ret[0]} {name}({plist})\n    {{")
            members += self.call_body(ref, m, list(zip(pnames, ps)), ret, "0" if is_static else inst, "        ")
            members.append("    }")
            hk = name.lstrip("@")
            cnt = sum(1 for h in hooks if h[0] == hk or h[0].startswith(hk + "_"))
            hooks.append((hk if cnt == 0 else f"{hk}_{cnt}", ref, m))

        # fields
        fidx = 0
        for f in c["fields"]:
            if f.get("literal") or "<" in f["name"] or (is_struct and not f.get("static")):
                continue
            t = self.map_type(f["type"])
            if t is None or t[1] == "nullable":
                self.skipped["field"] += 1
                continue
            name = ident(f["name"])
            if name.lstrip("@") in used:
                name = ident("f_" + f["name"])
            if name.lstrip("@") in used:
                continue
            used.add(name.lstrip("@"))
            lookups.append(f"    static global::H3Lib.Il2CppField __f{fidx};")
            lookups.append(f"    static global::H3Lib.Il2CppField _f{fidx} => __f{fidx}.IsNull ? (__f{fidx} = M.Class.Field({cs_string(f['name'])})) : __f{fidx};")
            fr = f"_f{fidx}"
            fidx += 1
            is_static = f.get("static", False)
            st = "static " if is_static else ""
            tt, how = t
            if is_static:
                if how in ("prim", "enum", "struct"):
                    g, s = f"{fr}.GetStatic<{tt}>()", f"{fr}.SetStatic(value)"
                elif how == "string":
                    g, s = f"global::H3Lib.Il2Cpp.ToManaged({fr}.GetStaticObject())", f"{fr}.SetStaticObject(value == null ? 0 : global::H3Lib.Il2Cpp.String(value))"
                elif how == "wrap":
                    g, s = self.from_expr(tt, f"{fr}.GetStaticObject()"), f"{fr}.SetStaticObject((nint)value)"
                else:
                    g, s = f"{fr}.GetStaticObject()", f"{fr}.SetStaticObject(value)"
            else:
                if how in ("prim", "enum", "struct"):
                    g, s = f"{fr}.Get<{tt}>(Ptr)", f"{fr}.Set(Ptr, value)"
                elif how == "string":
                    g, s = f"global::H3Lib.Il2Cpp.ToManaged({fr}.GetObject(Ptr))", f"{fr}.SetObject(Ptr, value == null ? 0 : global::H3Lib.Il2Cpp.String(value))"
                elif how == "wrap":
                    g, s = self.from_expr(tt, f"{fr}.GetObject(Ptr)"), f"{fr}.SetObject(Ptr, (nint)value)"
                else:
                    g, s = f"{fr}.GetObject(Ptr)", f"{fr}.SetObject(Ptr, value)"
            members.append(f"    public {st}{tt} {name} {{ get => {g}; set => {s}; }}")

        # events, and fields with a delegate that the game uses like one
        events = {m["name"][4:]: (m["params"][0]["type"], m.get("static")) for m in methods
                  if m["name"].startswith("add_") and len(m["params"]) == 1}
        fields = {}
        for f in c["fields"]:
            auto = AUTO.match(f["name"])
            if ("<" not in f["name"] or auto) and not f.get("literal"):
                shown = auto.group(1) if auto else f["name"]
                if shown not in events:
                    events[shown] = (f["type"], f.get("static"))
                    fields[shown] = f["name"]
        for event, (t, is_static) in sorted(events.items()):
            if is_struct or t["kind"] not in (18, 21):
                continue
            passed = self.unity_event(t)
            if passed is None:
                values, signature = self.event_values(t["name"]), self.event_signature(t["name"])
            else:
                values = self.event_values("System.Action" + passed)
                signature = "UnityEngine.Events.UnityAction" + (passed or "()")
            event_name = fields.get(event, event)
            name = "Listen" + ident(event).lstrip("@")[:1].upper() + ident(event).lstrip("@")[1:]
            if values is None or name in used:
                continue
            used.add(name)
            self.event_count += 1
            action = "global::System.Action" + (f"<{', '.join(tt for tt, _ in values)}>" if values else "")
            members.append(f"    /// <summary>Calls your function when {event} is raised.</summary>")
            members.append(f"    public {'static ' if is_static else ''}global::H3Lib.GameListener {name}({action} action) =>")
            members.append(f"        global::H3Lib.GameEvent.Listen(M.Class, {'0' if is_static else 'Ptr'}, {cs_string(event_name)}, "
                           f"(ref global::H3Lib.EventValues v) => action({', '.join(read for _, read in values)}), {cs_string(signature)});")

        out += lookups
        out += members
        if hooks:
            out.append(f"    /// <summary>The game methods of {simple}, for Hook.Install.</summary>")
            out.append(f"    public static {is_new}class Methods\n    {{")
            for hk, ref, m in hooks:
                out.append(f"        public static global::H3Lib.Il2CppMethod {ident(hk)} => {ref};")
            out.append("    }")
        out.append("}\n")

    def write(self, outdir):
        os.makedirs(outdir, exist_ok=True)
        for f in os.listdir(outdir):
            if f.endswith(".g.cs"):
                os.remove(os.path.join(outdir, f))
        by_asm = defaultdict(lambda: defaultdict(list))
        for k, (cns, _) in self.cs_name.items():
            c = self.classes[k]
            by_asm[c["asm"]][cns].append(c)
        total = 0
        for asm, nss in sorted(by_asm.items()):
            out = ["// Generated by tools/gen_wrappers.py from the game's metadata (H3Dump). Do not edit.",
                   f"// {asm}, game {self.game}",
                   "#nullable enable",
                   "#pragma warning disable CS0108, CS0109, CS0114, CS8603, CS8618, CS8625, CS8981",
                   ""]
            n = 0
            for cns in sorted(nss):
                out.append(f"namespace {cns}\n{{")
                body = []
                for c in sorted(nss[cns], key=self.key):
                    if c["kind"] == "enum":
                        self.emit_enum(c, body)
                    else:
                        self.emit_class(c, body)
                    n += 1
                out += ["    " + l if l else l for l in "\n".join(body).split("\n")]
                out.append("}\n")
            path = os.path.join(outdir, asm.replace(".dll", "") + ".g.cs")
            with open(path, "w", encoding="utf-8", newline="\n") as fh:
                fh.write("\n".join(out))
            print(f"{asm}: {n} types -> {path} ({os.path.getsize(path) // 1024} KB)")
            total += n
        with open(os.path.join(outdir, "H3Lib.Hooks.g.cs"), "w", encoding="utf-8", newline="\n") as fh:
            fh.write(hooks_source())
        with open(os.path.join(outdir, "H3Lib.Game.g.cs"), "w", encoding="utf-8", newline="\n") as fh:
            fh.write("// Generated by tools/gen_wrappers.py. Do not edit.\nnamespace H3Lib;\n\npublic static partial class H3LibInfo\n{\n"
                     f'    public const string MadeFor = "{self.game}";\n}}\n')
        print(f"total {total} types; {self.event_count} events; skipped members (types not expressible): {dict(self.skipped)}")


def main():
    if len(sys.argv) < 3:
        print(__doc__)
        sys.exit(1)
    dump = json.load(open(sys.argv[1], encoding="utf-8"))
    prefixes = sys.argv[3:] or ["Footlong", "UnityEngine", "Unity.InputSystem", "Unity.TextMeshPro"]
    Gen(dump, prefixes).write(sys.argv[2])


if __name__ == "__main__":
    main()
