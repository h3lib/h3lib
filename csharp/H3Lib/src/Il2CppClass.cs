using System;
using System.Collections.Generic;
using System.Text;

namespace H3Lib;

// A game class (Il2CppClass*). Find with Il2CppClass.Find("Footlong.VendOS", "VendOS").
public readonly unsafe struct Il2CppClass(nint ptr) : IEquatable<Il2CppClass>
{
    public nint Ptr { get; } = ptr;
    public bool IsNull => Ptr == 0;

    public string Name => Il2Cpp.Str(Il2Cpp.Api.class_get_name(Ptr)) ?? "";
    public string Namespace => Il2Cpp.Str(Il2Cpp.Api.class_get_namespace(Ptr)) ?? "";
    public string FullName => Namespace.Length == 0 ? Name : Namespace + "." + Name;
    public Il2CppClass Parent => new(Il2Cpp.Api.class_get_parent(Ptr));

    // Whether it is that class or comes from it.
    public bool Is(Il2CppClass other)
    {
        Il2CppClass c = this;
        while (!c.IsNull && c != other) c = c.Parent;
        return !c.IsNull;
    }

    // The class's System.Type object, for game methods that take a Type (GetComponent(Type), ...).
    public nint TypeObject => Il2Cpp.Api.type_get_object(Il2Cpp.Api.class_get_type(Ptr));

    // Searches every loaded assembly. Returns a null class (and logs) if there is none.
    public static Il2CppClass TryFind(string ns, string name)
    {
        if (!Il2Cpp.Ready) throw new InvalidOperationException($"too early to use the game ({name}): do it in OnLoad or later");
        nuint count = 0;
        nint* assemblies = Il2Cpp.Api.domain_get_assemblies(Il2Cpp.Api.domain_get(), &count);
        fixed (byte* n = Native.Utf8Z(ns))
        fixed (byte* c = Native.Utf8Z(name))
        {
            for (nuint i = 0; i < count; i++)
            {
                nint k = Il2Cpp.Api.class_from_name(Il2Cpp.Api.assembly_get_image(assemblies[i]), n, c);
                if (k != 0) return new Il2CppClass(k);
            }
        }
        Log.Error($"class {ns}.{name} not found");
        return default;
    }

    // A class nested in this one (Outer/Inner), or a null class (logged).
    public Il2CppClass TryNested(string name)
    {
        if (IsNull) return default;
        nint iter = 0, k;
        while ((k = Il2Cpp.Api.class_get_nested_types(Ptr, &iter)) != 0)
            if (Il2Cpp.Str(Il2Cpp.Api.class_get_name(k)) == name) return new Il2CppClass(k);
        Log.Error($"class {FullName}/{name} not found");
        return default;
    }

    public Il2CppClass Nested(string name)
    {
        Il2CppClass k = TryNested(name);
        if (k.IsNull) throw new MissingMemberException($"class {FullName}/{name} not found{H3LibInfo.WrongGame}");
        return k;
    }

    // Like TryFind, but throws when the class is missing.
    public static Il2CppClass Find(string ns, string name)
    {
        Il2CppClass k = TryFind(ns, name);
        if (k.IsNull) throw new MissingMemberException($"class {ns}.{name} not found{H3LibInfo.WrongGame}");
        return k;
    }

    // The non-generic method declared on this class (not inherited) with this name and these exact
    // parameter types, as il2cpp names them: "System.Boolean", "UnityEngine.Vector3",
    // "System.Collections.Generic.List<UnityEngine.GameObject>". No parameters = no types.
    // On failure logs every overload with that name, so the right spelling is in the log.
    public Il2CppMethod TryMethod(string name, params string[] paramTypes)
    {
        if (IsNull) return default;
        foreach (Il2CppMethod m in Methods())
        {
            if (m.Name != name || m.IsGeneric || m.ParamCount != paramTypes.Length) continue;
            bool match = true;
            for (int i = 0; i < paramTypes.Length && match; i++) match = m.ParamTypeName(i) == paramTypes[i];
            if (match) return m;
        }

        Log.Error($"method {FullName}::{name}({string.Join(", ", paramTypes)}) not found; overloads with that name:");
        int n = 0;
        foreach (Il2CppMethod m in Methods())
        {
            if (m.Name != name) continue;
            Log.Error($"  {m}{(m.IsGeneric ? " [generic]" : "")}");
            n++;
        }
        if (n == 0) Log.Error("  (none)");
        return default;
    }

    public Il2CppMethod Method(string name, params string[] paramTypes)
    {
        Il2CppMethod m = TryMethod(name, paramTypes);
        if (m.IsNull) throw new MissingMemberException($"method {FullName}::{name}({string.Join(", ", paramTypes)}) not found{H3LibInfo.WrongGame}");
        return m;
    }

    public List<Il2CppMethod> Methods()
    {
        var list = new List<Il2CppMethod>();
        nint iter = 0;
        nint m;
        while ((m = Il2Cpp.Api.class_get_methods(Ptr, &iter)) != 0) list.Add(new Il2CppMethod(m));
        return list;
    }

    public Il2CppField TryField(string name)
    {
        if (IsNull) return default;
        nint f;
        fixed (byte* n = Native.Utf8Z(name)) f = Il2Cpp.Api.class_get_field_from_name(Ptr, n);
        if (f == 0) Log.Error($"field {FullName}.{name} not found");
        return new Il2CppField(f);
    }

    internal bool HasField(string name)
    {
        fixed (byte* n = Native.Utf8Z(name)) return Il2Cpp.Api.class_get_field_from_name(Ptr, n) != 0;
    }

    public Il2CppField Field(string name)
    {
        Il2CppField f = TryField(name);
        if (f.IsNull) throw new MissingMemberException($"field {FullName}.{name} not found{H3LibInfo.WrongGame}");
        return f;
    }

    // A new, unconstructed instance (no constructor runs).
    public nint New() => Il2Cpp.Api.object_new(Ptr);

    public override string ToString() => IsNull ? "(null class)" : FullName;
    public bool Equals(Il2CppClass other) => Ptr == other.Ptr;
    public override bool Equals(object? obj) => obj is Il2CppClass k && Equals(k);
    public override int GetHashCode() => Ptr.GetHashCode();
    public static bool operator ==(Il2CppClass a, Il2CppClass b) => a.Ptr == b.Ptr;
    public static bool operator !=(Il2CppClass a, Il2CppClass b) => a.Ptr != b.Ptr;
}
