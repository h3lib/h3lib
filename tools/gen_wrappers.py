"""Generates H3Lib's typed C# wrappers from the h3dump.json the H3Dump mod writes.

Usage: python tools/gen_wrappers.py metadata/h3dump.json csharp/H3Lib/generated [assembly prefix ...]
       (default prefix: Footlong, which covers Footlong*.dll and FootlongAI.dll)

For each class of those assemblies (not generic, not compiler-generated) it writes a C# class in
namespace H3Game.<game namespace>, nested classes flattened as Outer_Inner:
  - a wrapper class deriving from its game parent's wrapper (H3Lib.Unity's hand-written ones for the
    core Unity classes, H3Lib.Il2CppObject at the top);
  - properties for the game's properties and fields, methods for its methods. Calls go through
    il2cpp_runtime_invoke (game exceptions become Il2CppException) and virtual methods are resolved
    on the object first, so overrides run;
  - Methods.<name>: the Il2CppMethod of each method, for Hook.Install;
  - C# enums for the game's enums.
Members whose types the wrappers can't express (by-ref, pointers, generic parameters, structs other
than Unity's math types) are left out; the count per assembly is printed.

Types: primitives and enums as themselves, string as string, Vector3 & co as H3Lib.Unity structs,
wrapped classes as their wrapper, any other object as nint.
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

# Game classes with hand-written wrappers in H3Lib.Unity: used as bases and types, not generated.
HANDWRITTEN = {
    "UnityEngine.Object": "global::H3Lib.Unity.UnityObject",
    "UnityEngine.GameObject": "global::H3Lib.Unity.GameObject",
    "UnityEngine.Component": "global::H3Lib.Unity.Component",
    "UnityEngine.Behaviour": "global::H3Lib.Unity.Behaviour",
    "UnityEngine.MonoBehaviour": "global::H3Lib.Unity.MonoBehaviour",
    "UnityEngine.Transform": "global::H3Lib.Unity.Transform",
}
STRUCTS = {
    "UnityEngine.Vector3": "global::H3Lib.Unity.Vector3",
    "UnityEngine.Vector2": "global::H3Lib.Unity.Vector2",
    "UnityEngine.Quaternion": "global::H3Lib.Unity.Quaternion",
    "UnityEngine.Color": "global::H3Lib.Unity.Color",
    "UnityEngine.Color32": "global::H3Lib.Unity.Color32",
    "UnityEngine.Rect": "global::H3Lib.Unity.Rect",
}
# Generic types that are structs; the dump leaves out the .NET base library, so name them here.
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


class Gen:
    def __init__(self, dump, prefixes):
        self.classes = {}
        for c in dump["classes"]:
            self.classes[self.key(c)] = c
        self.prefixes = prefixes
        self.skipped = defaultdict(int)
        self.wrap = {}       # game full name -> C# full type name (wrapper classes)
        self.enums = {}      # game full name -> C# full type name
        self.cs_name = {}    # game full name -> (C# namespace, C# simple name)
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
        if c["kind"] not in ("class", "enum") or c.get("generic"):
            return False
        k = c
        while True:
            if "<" in k["name"] or "`" in k["name"] or k.get("generic"):
                return False
            if "declaring" not in k:
                return True
            k = self.classes.get(k["declaring"])
            if k is None:
                return False

    def plan(self):
        wanted = [c for c in self.classes.values() if self.wanted(c)]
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
            target = self.enums if c["kind"] == "enum" else self.wrap
            target[k] = "global::" + full

    # --- types -------------------------------------------------------------------------------

    def enum_prim(self, cls):
        c = self.classes.get(cls)
        if c and c["kind"] == "enum":
            return PRIM_BY_NAME.get(c.get("enumBase", "System.Int32"), "int")
        return None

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
        if k == 17:
            if cls in self.enums:
                return self.enums[cls], "enum"
            p = self.enum_prim(cls)
            if p:
                return p, "prim"
            if cls in STRUCTS:
                return STRUCTS[cls], "struct"
            return None
        if k in (18, 28, 29, 20):
            if cls in self.wrap:
                return self.wrap[cls] + "?", "wrap"
            if cls in HANDWRITTEN:
                return HANDWRITTEN[cls] + "?", "wrap"
            return "nint", "ptr"
        if k == 21:
            c = self.classes.get(cls) if cls else None
            if c is not None:
                return ("nint", "ptr") if c["kind"] in ("class", "interface") else None
            if cls is None or VALUETYPE_GENERICS.match(cls):
                return None
            return "nint", "ptr"
        return None

    def base_of(self, c):
        p = c.get("parent")
        while p:
            if p in self.wrap:
                return self.wrap[p]
            if p in HANDWRITTEN:
                return HANDWRITTEN[p]
            pc = self.classes.get(p)
            if pc is None:
                break
            p = pc.get("parent")
        return "global::H3Lib.Il2CppObject"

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

    def call_body(self, mref, m, params, ret, is_static, indent):
        """C# statements calling the method through runtime_invoke. params: [(cs name, (type, how))]."""
        lines = []
        n = len(params)
        args = "null"
        if n:
            lines.append(f"nint* __a = stackalloc nint[{n}];")
            for i, (pn, (pt, how)) in enumerate(params):
                if how in ("prim", "enum", "struct"):
                    lines.append(f"__a[{i}] = (nint)(&{pn});")
                elif how == "string":
                    lines.append(f"__a[{i}] = {pn} == null ? 0 : global::H3Lib.Il2Cpp.String({pn});")
                elif how == "wrap":
                    lines.append(f"__a[{i}] = (nint){pn};")
                else:
                    lines.append(f"__a[{i}] = {pn};")
            args = "__a"
        self_expr = "0" if is_static else "Ptr"
        target = mref if (is_static or not m.get("virtual")) else f"{mref}.ForObject(Ptr)"
        call = f"{target}.InvokeRaw({self_expr}, {args})"
        rt, how = ret
        if how == "void":
            lines.append(call + ";")
        else:
            lines.append(f"nint __r = {call};")
            if how in ("prim", "enum", "struct"):
                lines.append(f"return __r == 0 ? default : *({rt}*)global::H3Lib.Il2Cpp.Unbox(__r);")
            elif how == "string":
                lines.append("return global::H3Lib.Il2Cpp.ToManaged(__r);")
            elif how == "wrap":
                lines.append(f"return {rt.rstrip('?')}.From(__r);")
            else:
                lines.append("return __r;")
        return [indent + l for l in lines]

    def emit_class(self, c, out):
        k = self.key(c)
        _, simple = self.cs_name[k]
        base = self.base_of(c)
        is_new = "" if base == "global::H3Lib.Il2CppObject" else "new "
        abstract = ""
        out.append(f"// {k} ({c['asm']})")
        out.append(f"public unsafe partial class {simple} : {base}\n{{")
        out.append(f"    public {simple}(nint ptr) : base(ptr) {{ }}")
        out.append(f"    public static {is_new}{simple}? From(nint p) => p == 0 ? null : new {simple}(p);")
        out.append(f"    static class M {{ public static readonly global::H3Lib.Il2CppClass Class = {self.lookup_expr(c)}; }}")
        out.append(f"    public static {is_new}global::H3Lib.Il2CppClass GameClass => M.Class;")

        used = {simple.lstrip("@"), "Ptr", "Class", "GameClass", "From", "Equals", "GetHashCode", "ToString", "M", "Methods",
                "GetType", "MemberwiseClone", "Finalize"}
        lookups = []   # lines defining lazy statics
        members = []
        hooks = []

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
                members += self.call_body(ref, getter, [], t, is_static, "            ")
                members.append("        }")
            if setter:
                consumed.add(id(setter))
                ref = method_ref(setter)
                members.append("        set\n        {")
                members += self.call_body(ref, setter, [("value", t)], ("void", "void"), is_static, "            ")
                members.append("        }")
            members.append("    }")

        # methods
        sigs = set()
        method_names = defaultdict(int)
        for m in methods:
            if id(m) in consumed or m.get("generic") or m["name"].startswith(".") or "<" in m["name"] \
                    or m["name"].startswith("op_") or "." in m["name"]:
                continue
            ret = self.map_type(m["ret"], allow_void=True)
            ps = [self.map_type(p["type"]) for p in m["params"]]
            if ret is None or any(p is None for p in ps):
                self.skipped["method"] += 1
                continue
            name = ident(m["name"])
            if name.lstrip("@") in used and name.lstrip("@") not in method_names:
                name += "_"
            sig = (name, tuple(p[0].rstrip("?") for p in ps), m.get("static", False))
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
            plist = ", ".join(f"{p[0]} {n}" for p, n in zip(ps, pnames))
            members.append(f"    public {st}{ret[0]} {name}({plist})\n    {{")
            members += self.call_body(ref, m, list(zip(pnames, ps)), ret, is_static, "        ")
            members.append("    }")
            hk = name.lstrip("@")
            cnt = sum(1 for h in hooks if h[0] == hk or h[0].startswith(hk + "_"))
            hooks.append((hk if cnt == 0 else f"{hk}_{cnt}", ref, m))

        # fields
        fidx = 0
        for f in c["fields"]:
            if f.get("literal") or "<" in f["name"]:
                continue
            t = self.map_type(f["type"])
            if t is None:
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
                    g, s = f"{tt.rstrip('?')}.From({fr}.GetStaticObject())", f"{fr}.SetStaticObject((nint)value)"
                else:
                    g, s = f"{fr}.GetStaticObject()", f"{fr}.SetStaticObject(value)"
            else:
                if how in ("prim", "enum", "struct"):
                    g, s = f"{fr}.Get<{tt}>(Ptr)", f"{fr}.Set(Ptr, value)"
                elif how == "string":
                    g, s = f"global::H3Lib.Il2Cpp.ToManaged({fr}.GetObject(Ptr))", f"{fr}.SetObject(Ptr, value == null ? 0 : global::H3Lib.Il2Cpp.String(value))"
                elif how == "wrap":
                    g, s = f"{tt.rstrip('?')}.From({fr}.GetObject(Ptr))", f"{fr}.SetObject(Ptr, (nint)value)"
                else:
                    g, s = f"{fr}.GetObject(Ptr)", f"{fr}.SetObject(Ptr, value)"
            members.append(f"    public {st}{tt} {name} {{ get => {g}; set => {s}; }}")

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
                   f"// {asm}, game 20261210B",
                   "#nullable enable",
                   "#pragma warning disable CS0108, CS0109, CS0114, CS8618, CS8625",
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
        print(f"total {total} types; skipped members (types not expressible): {dict(self.skipped)}")


def main():
    if len(sys.argv) < 3:
        print(__doc__)
        sys.exit(1)
    dump = json.load(open(sys.argv[1], encoding="utf-8"))
    prefixes = sys.argv[3:] or ["Footlong"]
    Gen(dump, prefixes).write(sys.argv[2])


if __name__ == "__main__":
    main()
