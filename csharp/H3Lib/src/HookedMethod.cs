using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;

namespace H3Lib;

// Behind Hook.Before and Hook.After.
//
// NativeAOT can't make code while it runs, so there is a fixed number of functions that the game can call
// (HookStubs, generated), and each hooked method gets one. It hands every register and stack place that
// arguments can be in to this class, which knows from the method's signature which of them are used
// (arm64's calling convention, AAPCS64) and copies the arguments together.
//
// The original runs through il2cpp_runtime_invoke (see Original), which catches the game's exceptions.
sealed unsafe class HookedMethod
{
    internal const DynamicallyAccessedMemberTypes Constructors =
        DynamicallyAccessedMemberTypes.PublicConstructors | DynamicallyAccessedMemberTypes.NonPublicConstructors;

    // In il2cpp's MethodInfo in Unity 6.
    const int ClassOffset = 32, TokenOffset = 72, GenericFlagsOffset = 83, FullySharedGeneric = 8;
    const uint Abstract = 0x400;
    const int Words = 16 + HookStubs.StackWords;   // x0 to x7, d0 to d7, the stack

    static readonly Dictionary<nint, HookedMethod> known = new();   // also the lock for adding and removing
    static readonly HookedMethod[] whole = new HookedMethod[HookStubs.WholeSlots];
    static readonly HookedMethod[] floats = new HookedMethod[HookStubs.FloatSlots];
    static readonly HookedMethod[] large = new HookedMethod[HookStubs.LargeSlots];

    internal readonly string Name;
    internal readonly HookPlace[] Arguments;   // the object first, if there is one
    internal readonly HookShape Result;
    readonly Il2CppMethod _method;
    readonly bool _static;
    readonly int _valueWords;
    Il2CppMethod _original;   // null until the method is hooked
    // Replaced, never changed: the game may be going through it.
    volatile HookListener[] _listeners = [];
    int _failed;

    // Throws if we can't hook this method. Changes nothing yet.
    internal static HookedMethod Of(Il2CppMethod method)
    {
        if (method.IsNull) throw new ArgumentException("Hook: null method");
        lock (known)
        {
            if (!known.TryGetValue(method.Ptr, out HookedMethod? m)) known[method.Ptr] = m = new HookedMethod(method);
            return m;
        }
    }

    HookedMethod(Il2CppMethod method)
    {
        _method = method;
        Name = method.ToString();
        nint owner = method.DeclaringClass.Ptr;
        if (method.IsGeneric || Il2Cpp.Api.class_is_generic(owner)) throw Unsupported("it is generic");
        uint more;
        // An interface's has a code pointer all the same, to a stub that many methods share.
        if ((!MonoLayer.Active && method.CodePointer == 0) || (Il2Cpp.Api.method_get_flags(method.Ptr, &more) & Abstract) != 0) throw Unsupported("it has no code. If it is abstract or an interface's, hook the method of the class that implements it");
        if (!MonoLayer.Active && (*(byte*)(method.Ptr + GenericFlagsOffset) & FullySharedGeneric) != 0) throw Unsupported("its code is shared between all types");

        const uint isStatic = 0x10;
        uint implementation;
        _static = (Il2Cpp.Api.method_get_flags(method.Ptr, &implementation) & isStatic) != 0;

        var places = new List<HookPlace>();
        int x = 0, d = 0, stack = 0, words = 0;

        // Where the next argument of so many words is. When one doesn't fit, all later ones go on the stack.
        int Whole(int count)
        {
            if (x + count <= 8) return (x += count) - count;
            x = 8;
            return Stack(count);
        }

        int Stack(int count) => 16 + (stack += count) - count;

        void Add(HookShape shape, bool byRef, string name)
        {
            int size = byRef ? 8 : shape.Size, count = (size + 7) / 8;
            var place = new HookPlace { Shape = shape, ByRef = byRef, Name = name, Offset = words * 8, Size = size };
            if (!byRef && shape.Floats > 0)
            {
                if (d + shape.Floats <= 8)
                {
                    place.From = 8 + d;
                    place.InFloatRegisters = true;
                    d += shape.Floats;
                }
                else
                {
                    d = 8;
                    place.From = Stack(count);
                }
            }
            else if (size > 16)
            {
                place.From = Whole(1);
                place.Pointed = true;
            }
            else
            {
                place.From = Whole(count);
            }
            words += count;
            places.Add(place);
        }

        try
        {
            // A struct's method gets a pointer to it.
            if (!_static) Add(HookShape.Of(Il2Cpp.Api.class_get_type(owner)), Il2Cpp.Api.class_is_valuetype(owner), "the object");
            for (int i = 0; i < method.ParamCount; i++)
            {
                nint type = Il2Cpp.Api.method_get_param(method.Ptr, (uint)i);
                string? name = Il2Cpp.Str(Il2Cpp.Api.method_get_param_name(method.Ptr, (uint)i));
                Add(HookShape.Of(type), Il2Cpp.Api.type_is_byref(type), $"parameter {i + 1} ({name})");
            }
            nint result = Il2Cpp.Api.method_get_return_type(method.Ptr);
            if (Il2Cpp.Api.type_is_byref(result)) throw new NotSupportedException("it gives back a reference");
            Result = HookShape.Of(result);
        }
        catch (NotSupportedException e)
        {
            throw Unsupported(e.Message);
        }
        Whole(1);   // the MethodInfo
        if (!MonoLayer.Active && stack > HookStubs.StackWords) throw Unsupported("it has too many parameters");
        if (!MonoLayer.Active && Result.IsLarge && HookStubs.LargeSizes.IndexOf(Result.Size) < 0) throw Unsupported($"it gives back a struct of {Result.Size} bytes");
        Arguments = places.ToArray();
        _valueWords = words;
    }

    NotSupportedException Unsupported(string why) => new($"Can't hook {Name}: {why}.");

    // --- listeners -------------------------------------------------------------------------------

    internal HookListener Add(bool before, HookHandler handler)
    {
        var listener = new HookListener(this, before, handler);
        lock (known)
        {
            HookListener[] others = _listeners;
            _listeners = [.. others, listener];
            try
            {
                if (_original.IsNull) Install();
            }
            catch
            {
                _listeners = others;
                throw;
            }
        }
        return listener;
    }

    // The hook itself stays when the last one is gone: another mod may have hooked the method after us and
    // call ours as its original.
    internal void Remove(HookListener listener)
    {
        lock (known) _listeners = Array.FindAll(_listeners, l => l != listener);
    }

    void Install()
    {
        if (MonoLayer.Active)
        {
            MonoBridge.Hook(this, _method.Ptr);
            _original = _method;
            return;
        }
        HookedMethod[] slots = Result.IsLarge ? large : Result.Floats > 0 ? floats : whole;
        int first = Result.IsLarge ? HookStubs.LargeSizes.IndexOf(Result.Size) * HookStubs.SlotsPerSize : 0;
        int count = Result.IsLarge ? HookStubs.SlotsPerSize : slots.Length;
        int slot = Array.IndexOf(slots, null, first, count);
        if (slot < 0)
            throw Unsupported($"this mod already hooks {count} methods that give back {(Result.IsLarge ? $"{Result.Size} bytes" : Result.Floats > 0 ? "floats" : "the same kind of thing")}, and there is no room for more");

        nint stub = Result.IsLarge ? HookStubs.Large(slot) : Result.Floats > 0 ? HookStubs.Float(slot) : HookStubs.Whole(slot);
        slots[slot] = this;
        try
        {
            Hook.Install(_method, (void*)stub, code =>
            {
                Il2CppMethod original = Original.Of(_method, code);
                // It is kept by code, and the game's linker may have given two equal methods the same code.
                if (*(nint*)(original.Ptr + ClassOffset) != *(nint*)(_method.Ptr + ClassOffset)
                    || *(uint*)(original.Ptr + TokenOffset) != *(uint*)(_method.Ptr + TokenOffset))
                    throw Unsupported($"it has the same code as {original}, which is hooked already");
                _original = original;
            });
        }
        catch
        {
            if (_original.IsNull) slots[slot] = null!;   // not live
            throw;
        }
    }

    // The first few only: a method can run many times in each frame.
    internal static void LogFailure(string where, string what, ref int count, ModIdentity mod)
    {
        const int most = 10;
        int n = Interlocked.Increment(ref count);
        if (n > most)
        {
            count = most;
            return;
        }
        Log.Error($"{where}: {what}", mod);
        if (n == most) Log.Error($"{where}: more of these won't be logged", mod);
    }

    // --- calls from the game -----------------------------------------------------------------------

    internal static HookStubs.InWhole Whole(nint x0, nint x1, nint x2, nint x3, nint x4, nint x5, nint x6, nint x7,
        double d0, double d1, double d2, double d3, double d4, double d5, double d6, double d7,
        nint s0, nint s1, nint s2, nint s3, nint s4, nint s5, nint s6, nint s7, int slot)
    {
        nint* words = stackalloc nint[Words];
        Save(words, x0, x1, x2, x3, x4, x5, x6, x7, d0, d1, d2, d3, d4, d5, d6, d7, s0, s1, s2, s3, s4, s5, s6, s7);
        HookStubs.InWhole result = default;
        whole[slot].Called(words, (byte*)&result);
        return result;
    }

    internal static HookStubs.InFloats Float(nint x0, nint x1, nint x2, nint x3, nint x4, nint x5, nint x6, nint x7,
        double d0, double d1, double d2, double d3, double d4, double d5, double d6, double d7,
        nint s0, nint s1, nint s2, nint s3, nint s4, nint s5, nint s6, nint s7, int slot)
    {
        nint* words = stackalloc nint[Words];
        Save(words, x0, x1, x2, x3, x4, x5, x6, x7, d0, d1, d2, d3, d4, d5, d6, d7, s0, s1, s2, s3, s4, s5, s6, s7);
        HookStubs.InFloats packed = default, result = default;
        HookedMethod m = floats[slot];
        m.Called(words, (byte*)&packed);
        // One register for each float.
        for (int i = 0; i < m.Result.Floats; i++)
            ((long*)&result)[i] = m.Result.FloatSize == 8 ? ((long*)&packed)[i] : ((uint*)&packed)[i];
        return result;
    }

    internal static void Large(nint x0, nint x1, nint x2, nint x3, nint x4, nint x5, nint x6, nint x7,
        double d0, double d1, double d2, double d3, double d4, double d5, double d6, double d7,
        nint s0, nint s1, nint s2, nint s3, nint s4, nint s5, nint s6, nint s7, int slot, void* result)
    {
        nint* words = stackalloc nint[Words];
        Save(words, x0, x1, x2, x3, x4, x5, x6, x7, d0, d1, d2, d3, d4, d5, d6, d7, s0, s1, s2, s3, s4, s5, s6, s7);
        large[slot].Called(words, (byte*)result);
    }

    static void Save(nint* words, nint x0, nint x1, nint x2, nint x3, nint x4, nint x5, nint x6, nint x7,
        double d0, double d1, double d2, double d3, double d4, double d5, double d6, double d7,
        nint s0, nint s1, nint s2, nint s3, nint s4, nint s5, nint s6, nint s7)
    {
        words[0] = x0; words[1] = x1; words[2] = x2; words[3] = x3; words[4] = x4; words[5] = x5; words[6] = x6; words[7] = x7;
        double* d = (double*)(words + 8);
        d[0] = d0; d[1] = d1; d[2] = d2; d[3] = d3; d[4] = d4; d[5] = d5; d[6] = d6; d[7] = d7;
        nint* s = words + 16;
        s[0] = s0; s[1] = s1; s[2] = s2; s[3] = s3; s[4] = s4; s[5] = s5; s[6] = s6; s[7] = s7;
    }

    // result has room for what the method gives back (at least 16 bytes) and is all zero.
    void Called(nint* words, byte* result)
    {
        try
        {
            nint* values = stackalloc nint[_valueWords + 1];
            foreach (HookPlace place in Arguments)
            {
                nint* to = values + place.Offset / 8;
                if (place.Pointed) Buffer.MemoryCopy((void*)words[place.From], to, place.Size, place.Size);
                else if (place.InFloatRegisters) place.Shape.GatherFloats(words + place.From, (byte*)to);
                else for (int i = 0; i < (place.Size + 7) / 8; i++) to[i] = words[place.From + i];
            }

            var frame = new HookFrame { Values = (byte*)values, Result = result };
            HookListener[] listeners = _listeners;
            foreach (HookListener l in listeners)
                if (l.IsBefore) l.Run(&frame);
            if (!frame.Skipped) RunOriginal(values, result);
            frame.Done = true;
            foreach (HookListener l in listeners)
                if (!l.IsBefore) l.Run(&frame);
        }
        catch (Il2CppException e)
        {
            LogFailure("in the game's own code", $"{Name}: {e.Message}", ref _failed, ModIdentity.Library);
        }
        catch (Exception e)
        {
            LogFailure($"in the hook on {Name}", e.ToString(), ref _failed, ModIdentity.Of(e));
        }
    }

    // --- calls from a game on Mono -----------------------------------------------------------------
    //
    // There the original runs by itself between the two, and what it throws goes to its caller, as without a hook.

    // True to leave out the original.
    internal bool Before(nint arguments, nint result) => OnMono(arguments, result, true, false);
    internal void After(nint arguments, nint result, bool skipped) => OnMono(arguments, result, false, skipped);

    bool OnMono(nint arguments, nint gave, bool before, bool skipped)
    {
        HookListener[] listeners = _listeners;
        if (!Array.Exists(listeners, l => l.IsBefore == before)) return false;
        nint* objects = Il2Cpp.ArrayData<nint>(arguments);
        nint* values = stackalloc nint[_valueWords + 1];
        for (int i = 0; i < Arguments.Length; i++)
        {
            HookPlace place = Arguments[i];
            nint* to = values + place.Offset / 8;
            if (place.Shape.IsObject) *to = place.ByRef ? (nint)(objects + i) : objects[i];
            else if (place.ByRef) *to = (nint)Il2Cpp.Unbox(objects[i]);
            else Buffer.MemoryCopy(Il2Cpp.Unbox(objects[i]), to, place.Size, place.Size);
        }
        int room = Math.Max(16, Result.Size);
        byte* result = stackalloc byte[room];
        new Span<byte>(result, room).Clear();
        nint* box = Il2Cpp.ArrayData<nint>(gave);
        if (Result.IsObject) *(nint*)result = *box;
        else if (!Result.IsVoid && *box != 0) Buffer.MemoryCopy(Il2Cpp.Unbox(*box), result, room, Result.Size);

        var frame = new HookFrame { Values = (byte*)values, Result = result, Skipped = skipped, Done = !before };
        foreach (HookListener l in listeners)
            if (l.IsBefore == before) l.Run(&frame);

        if (before)
            for (int i = 0; i < Arguments.Length; i++)
            {
                HookPlace place = Arguments[i];
                nint* from = values + place.Offset / 8;
                if (place.ByRef) continue;   // changed where it is
                if (!place.Shape.IsObject) Buffer.MemoryCopy(from, Il2Cpp.Unbox(objects[i]), place.Size, place.Size);
                else if (objects[i] != *from) Il2Cpp.SetArrayItem(arguments, i, *from);
            }
        if ((!before || frame.Skipped) && !Result.IsVoid)
            Il2Cpp.SetArrayItem(gave, 0, Result.IsObject ? *(nint*)result : MonoBridge.Box(Result.BoxClass, result, Result.Size));
        return frame.Skipped;
    }

    void RunOriginal(nint* values, byte* result)
    {
        nint* args = stackalloc nint[Arguments.Length + 1];
        for (int i = 0; i < Arguments.Length; i++)
        {
            HookPlace place = Arguments[i];
            nint* at = values + place.Offset / 8;
            // il2cpp wants objects and references as they are, and a pointer to anything else.
            args[i] = place.ByRef || place.Shape.IsObject ? *at : (nint)at;
        }
        nint gave = _static ? _original.InvokeRaw(0, args) : _original.InvokeRaw(args[0], args + 1);
        if (Result.IsObject) *(nint*)result = gave;
        else if (!Result.IsVoid && gave != 0) Buffer.MemoryCopy(Il2Cpp.Unbox(gave), result, Result.Size, Result.Size);
    }
}

unsafe delegate void HookHandler(HookFrame* frame);

// One call of a hooked method.
unsafe struct HookFrame
{
    public byte* Values, Result;
    public bool Skipped, Done;

    public void Skip()
    {
        if (Done) throw new InvalidOperationException("The method has already run: only a function given to Hook.Before can skip it.");
        Skipped = true;
    }
}

// Where an argument comes from and where we put it.
sealed unsafe class HookPlace
{
    internal required HookShape Shape;
    internal required string Name;
    internal bool ByRef;              // a pointer to it is passed (ref, out, and the object of a struct's method)
    internal bool IsResult;
    internal int Offset, Size;        // in HookFrame.Values
    internal int From;                // the first word: 0 to 7 are x, 8 to 15 d, then the stack
    internal bool InFloatRegisters;   // one register for each float
    internal bool Pointed;            // the word is a pointer to a copy of it

    internal byte* At(HookFrame* frame)
    {
        if (IsResult) return frame->Result;
        byte* at = frame->Values + Offset;
        return ByRef ? *(byte**)at : at;
    }
}

// What arm64 needs to know about a type.
sealed unsafe class HookShape
{
    // il2cpp's numbers for kinds of types.
    const int Void = 1, Boolean = 2, Float = 12, Double = 13, String = 14, Pointer = 15, ValueType = 17, AClass = 18,
        Array = 20, GenericInstance = 21, IntPtr = 24, UIntPtr = 25, FunctionPointer = 27, Object = 28, PlainArray = 29;

    int _kind;
    internal string Name = "";
    internal Il2CppClass Class;
    internal int Size;
    internal int Floats;        // 1 to 4 if it is that many floats or doubles and nothing else, otherwise 0
    internal int FloatSize;
    internal bool HasObjects;   // or is one

    internal bool ByRef;        // only for an event's
    nint _type;

    internal Il2CppClass BoxClass => new(Il2Cpp.Api.class_from_type(_type));
    internal bool IsObject { get; private set; }
    internal bool IsVoid => _kind == Void;
    internal bool IsBool => _kind == Boolean;
    internal bool IsFloat => _kind == Float;
    internal bool IsDouble => _kind == Double;
    internal bool IsString => _kind == String;
    internal bool IsStruct => !IsObject && _kind is ValueType or GenericInstance;
    internal bool IsLarge => Size > 16 && Floats == 0;

    // Throws NotSupportedException if we don't know how it is passed.
    internal static HookShape Of(nint type, bool findRef)
    {
        HookShape shape = Of(type);
        shape.ByRef = findRef && Il2Cpp.Api.type_is_byref(type);
        return shape;
    }

    internal static HookShape Of(nint type)
    {
        var shape = new HookShape
        {
            _type = type,
            _kind = Il2Cpp.Api.type_get_type(type),
            Name = (Il2Cpp.Str(Il2Cpp.Api.type_get_name(type)) ?? "").TrimEnd('&'),
        };
        switch (shape._kind)
        {
            case Void:
                return shape;
            case >= Boolean and <= Double or IntPtr or UIntPtr:
                shape.Size = shape._kind switch { Boolean or 4 or 5 => 1, 3 or 6 or 7 => 2, 8 or 9 or Float => 4, _ => 8 };
                if (shape.IsFloat || shape.IsDouble) (shape.Floats, shape.FloatSize) = (1, shape.Size);
                return shape;
            case ValueType or GenericInstance or String or AClass or Array or Object or PlainArray:
                shape.Class = new Il2CppClass(Il2Cpp.Api.class_from_type(type));
                if (Il2Cpp.Api.class_is_valuetype(shape.Class.Ptr))
                {
                    shape.LookInside();
                    return shape;
                }
                shape.Size = 8;
                shape.IsObject = shape.HasObjects = true;
                return shape;
            default:
                throw new NotSupportedException($"{shape.Name} isn't supported");
        }
    }

    void LookInside()
    {
        // il2cpp_runtime_invoke turns these into something else.
        if (Class.Name == "Nullable`1") throw new NotSupportedException($"{Name} isn't supported");
        uint align = 0;
        Size = Il2Cpp.Api.class_value_size(Class.Ptr, &align);
        if (align > 8) throw new NotSupportedException($"{Name} isn't supported (aligned to {align} bytes)");
        int floats = 0, doubles = 0, others = 0;
        bool isExplicit = false;
        Count(Class.Ptr);
        if (others > 0 || (floats > 0 && doubles > 0) || floats + doubles == 0 || Size > 32) return;
        // Only floats: they each get a register, unless there is something about its layout.
        FloatSize = floats > 0 ? 4 : 8;
        if (isExplicit || (floats + doubles) * FloatSize != Size) throw new NotSupportedException($"{Name} isn't supported (unusual layout)");
        if (floats + doubles <= 4) Floats = floats + doubles;

        void Count(nint k)
        {
            const int layout = 0x18, explicitLayout = 0x10, isStatic = 0x10;
            if (Il2Cpp.Api.class_is_enum(k))
            {
                others++;
                return;
            }
            if ((Il2Cpp.Api.class_get_flags(k) & layout) == explicitLayout) isExplicit = true;
            nint iter = 0, f;
            while ((f = Il2Cpp.Api.class_get_fields(k, &iter)) != 0)
            {
                if ((Il2Cpp.Api.field_get_flags(f) & isStatic) != 0) continue;
                nint type = Il2Cpp.Api.field_get_type(f);
                int kind = Il2Cpp.Api.type_get_type(type);
                if (kind == Float) floats++;
                else if (kind == Double) doubles++;
                else if (kind is ValueType or GenericInstance && Il2Cpp.Api.class_from_type(type) is var inner && Il2Cpp.Api.class_is_valuetype(inner)) Count(inner);
                else
                {
                    others++;
                    if (kind is String or AClass or Array or GenericInstance or Object or PlainArray) HasObjects = true;
                }
            }
        }
    }

    internal void GatherFloats(nint* registers, byte* to)
    {
        for (int i = 0; i < Floats; i++)
        {
            if (FloatSize == 8) ((nint*)to)[i] = registers[i];
            else ((int*)to)[i] = *(int*)(registers + i);
        }
    }
}
