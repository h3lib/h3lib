using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace H3Lib;

// Behind Hook.Before and Hook.After: from the game's values to the types your function takes.

// HookArg and HookCall, which stand for more than a value.
interface IHookPart
{
    object Make(HookValues values);   // a HookPart of itself
}

// Makes one parameter of your function.
abstract unsafe class HookPart<T>
{
    internal abstract T Read(HookFrame* frame);
}

// Goes through the types your function takes and checks them against the method's.
sealed class HookValues(HookedMethod method)
{
    internal readonly HookedMethod Method = method;
    int _next;

    internal HookPart<T> Next<[DynamicallyAccessedMembers(HookedMethod.Constructors)] T>() =>
        default(T) is IHookPart part ? (HookPart<T>)part.Make(this) : NextArgument<T>();

    internal HookValue<T> NextArgument<[DynamicallyAccessedMembers(HookedMethod.Constructors)] T>()
    {
        if (_next == Method.Arguments.Length)
            throw new ArgumentException($"{Method.Name}: your function also takes a {typeof(T).Name}, but there are no more parameters. For what the method gives back, take a HookCall<{typeof(T).Name}>.");
        return HookValue<T>.For(Method, Method.Arguments[_next++]);
    }

    internal HookValue<T> Result<[DynamicallyAccessedMembers(HookedMethod.Constructors)] T>()
    {
        if (Method.Result.IsVoid) throw new ArgumentException($"{Method.Name} gives nothing back: take a HookCall instead of a HookCall<{typeof(T).Name}>.");
        return HookValue<T>.For(Method, new HookPlace { Shape = Method.Result, Name = "what it gives back", IsResult = true });
    }
}

abstract unsafe class HookValue<[DynamicallyAccessedMembers(HookedMethod.Constructors)] T>(HookPlace place) : HookPart<T>
{
    readonly HookPlace _place = place;

    protected abstract T From(byte* at);
    protected abstract void To(byte* at, T value);

    internal override T Read(HookFrame* frame)
    {
        byte* at = _place.At(frame);
        return at == null ? default! : From(at);
    }

    internal void Write(HookFrame* frame, T value)
    {
        byte* at = _place.At(frame);
        if (at != null) To(at, value);
    }

    void Store(byte* at, nint value)
    {
        // A reference may point into a game object, and then the game's garbage collector has to be told.
        if (_place.ByRef) Il2Cpp.Api.gc_wbarrier_set_field((nint)at, (nint*)at, value);
        else *(nint*)at = value;
    }

    internal static HookValue<T> For(HookedMethod method, HookPlace place)
    {
        HookShape shape = place.Shape;
        Type type = typeof(T);
        ArgumentException Wrong(string more = "") => new($"{method.Name}: {place.Name} is a {shape.Name}, but your function takes a {type.Name}.{more}");

        if (type == typeof(string)) return shape.IsString ? new Text(place) : throw Wrong();
        if (typeof(Il2CppObject).IsAssignableFrom(type))
        {
            if (!shape.IsObject) throw Wrong();
            if (type.IsAbstract || type.IsGenericType) throw new ArgumentException($"{method.Name}: {place.Name}: a function on a hook can't take a {type.Name}. Take it as nint, and use its From.");
            if (!IsNamedLike(type, shape.Class)) throw Wrong();
            return new Wrapped(place);
        }
        if (RuntimeHelpers.IsReferenceOrContainsReferences<T>()) throw Wrong();
        if (shape.IsObject) return type == typeof(nint) ? new Plain(place) : throw Wrong(" Take its wrapper, or nint.");
        if (Unsafe.SizeOf<T>() != shape.Size) throw Wrong($" The sizes are {shape.Size} and {Unsafe.SizeOf<T>()} bytes.");
        if (shape.IsFloat != (type == typeof(float)) || shape.IsDouble != (type == typeof(double)) || shape.IsBool != (type == typeof(bool))) throw Wrong();
        if (shape.IsStruct && !IsNamedLike(type, shape.Class)) throw Wrong();
        return new Plain(place);
    }

    // Whether a generated type is the one for this class or a class it derives from. With other types (your
    // own, or a parameter that is an interface or any object) we can't tell.
    static bool IsNamedLike(Type type, Il2CppClass k)
    {
        string? name = type.FullName;
        if (name == null || !name.StartsWith("H3Game.", StringComparison.Ordinal) || type.IsGenericType) return true;
        if (Il2Cpp.Api.class_is_interface(k.Ptr) || k.FullName == "System.Object") return true;
        for (; !k.IsNull; k = k.Parent)
            if (WrapperName(k) == name.TrimEnd('_')) return true;
        return false;
    }

    // As tools/gen_wrappers.py names it.
    static string WrapperName(Il2CppClass k)
    {
        string name = Clean(k.Name);
        nint outer;
        while ((outer = Il2Cpp.Api.class_get_declaring_type(k.Ptr)) != 0)
        {
            k = new Il2CppClass(outer);
            name = Clean(k.Name) + "_" + name;
        }
        return ("H3Game." + (k.Namespace.Length > 0 ? k.Namespace + "." : "") + name).TrimEnd('_');

        static string Clean(string s)
        {
            char[] c = s.ToCharArray();
            for (int i = 0; i < c.Length; i++)
                if (!char.IsAsciiLetterOrDigit(c[i])) c[i] = '_';
            return c.Length > 0 && char.IsAsciiDigit(c[0]) ? "_" + new string(c) : new string(c);
        }
    }

    // Numbers, enums, structs, and objects as nint.
    sealed class Plain(HookPlace place) : HookValue<T>(place)
    {
        protected override T From(byte* at) => Unsafe.ReadUnaligned<T>(at);

        protected override void To(byte* at, T value)
        {
            if (!_place.Shape.HasObjects || !_place.ByRef)
            {
                Unsafe.WriteUnaligned(at, value);
                return;
            }
            // Any part may be an object, and for the other parts the extra call does no harm.
            byte* from = (byte*)Unsafe.AsPointer(ref value);
            int i = 0, size = Unsafe.SizeOf<T>();
            for (; i + 8 <= size; i += 8) Store(at + i, *(nint*)(from + i));
            for (; i < size; i++) at[i] = from[i];
        }
    }

    // The wrapper classes. T could be any type here, so there is no From to call: make one and fill in the
    // pointer, which is all their constructors do.
    sealed class Wrapped(HookPlace place) : HookValue<T>(place)
    {
        protected override T From(byte* at)
        {
            nint p = *(nint*)at;
            if (p == 0) return default!;
            object made = RuntimeHelpers.GetUninitializedObject(typeof(T));
            HookPointer.Of((Il2CppObject)made) = p;
            return (T)made;
        }

        protected override void To(byte* at, T value) => Store(at, (Il2CppObject?)(object?)value);
    }

    // T is string.
    sealed class Text(HookPlace place) : HookValue<T>(place)
    {
        protected override T From(byte* at) => (T)(object)Il2Cpp.ToManaged(*(nint*)at)!;
        protected override void To(byte* at, T value) => Store(at, value == null ? 0 : Il2Cpp.String((string)(object)value));
    }
}

static class HookPointer
{
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "<Ptr>k__BackingField")]
    internal static extern ref nint Of(Il2CppObject o);
}
