using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace H3Lib;

// Hooks and events in a game on Mono. The plugin on the game's side (csharp/h3lib-pc) puts them in and calls back with the arguments
// in an array of game objects, so nothing here depends on how the processor passes them.
static unsafe class MonoBridge
{
    static readonly List<HookedMethod> hooked = [];
    static readonly ConcurrentDictionary<long, Action<nint, nint>> events = new();
    static readonly ConcurrentDictionary<nint, HookShape[]> shapes = new();   // of a delegate's parameters
    static long lastEvent;

    static Il2CppClass Bridge => Il2CppClass.Find("H3LibPC", "Bridge");

    public static void Connect()
    {
        nint before = (nint)(delegate* unmanaged[Cdecl]<int, nint, nint, int>)&Before, after = (nint)(delegate* unmanaged[Cdecl]<int, nint, nint, int, void>)&After;
        nint raised = (nint)(delegate* unmanaged[Cdecl]<long, nint, nint, void>)&Raised;
        Bridge.Method("Connect", "System.IntPtr", "System.IntPtr", "System.IntPtr").Invoke(0, Arg.Of(&before), Arg.Of(&after), Arg.Of(&raised));
    }

    public static void Hook(HookedMethod method, nint target)
    {
        int id;
        lock (hooked)
        {
            id = hooked.Count;
            hooked.Add(method);
        }
        Bridge.Method("Hook", "System.IntPtr", "System.Int32").Invoke(0, Arg.Of(&target), Arg.Of(&id));
    }

    // A game delegate that calls handler with the arguments and with an array of one for what it gives back.
    public static nint MakeDelegate(Il2CppClass type, nint target, Action<nint, nint> handler)
    {
        long id = Interlocked.Increment(ref lastEvent);
        events[id] = handler;
        return Bridge.Method("MakeDelegate", "System.Type", "System.Object", "System.Int64").Invoke(0, type.TypeObject, target, Arg.Of(&id));
    }

    // The registers that arm64 would have them in, which is what EventValues reads.
    public static void ToRegisters(Il2CppClass type, nint arguments, nint* whole, double* floating)
    {
        HookShape[] all = shapes.GetOrAdd(type.Ptr, _ =>
        {
            Il2CppMethod invoke = type.Methods().First(m => m.Name == "Invoke");
            return Enumerable.Range(0, invoke.ParamCount).Select(i => HookShape.Of(Il2Cpp.Api.method_get_param(invoke.Ptr, (uint)i), true)).ToArray();
        });
        nint* objects = Il2Cpp.ArrayData<nint>(arguments);
        int x = 0, d = 0;
        for (int i = 0; i < all.Length; i++)
        {
            HookShape shape = all[i];
            int words = shape.IsObject || shape.ByRef || shape.Size > 16 ? 1 : (shape.Size + 7) / 8;
            if (x + words > EventValues.Words || d + shape.Floats > EventValues.Words) throw new NotSupportedException("the event has too many values");
            if (shape.IsObject) whole[x++] = shape.ByRef ? (nint)(objects + i) : objects[i];
            else if (shape.ByRef) whole[x++] = (nint)Il2Cpp.Unbox(objects[i]);
            else if (shape.Floats > 0)
            {
                byte* from = (byte*)Il2Cpp.Unbox(objects[i]);
                for (int f = 0; f < shape.Floats; f++)
                {
                    if (shape.FloatSize == 8) floating[d++] = ((double*)from)[f];
                    else *(float*)(floating + d++) = ((float*)from)[f];
                }
            }
            else if (shape.Size > 16) whole[x++] = (nint)Il2Cpp.Unbox(objects[i]);
            else
            {
                whole[x] = 0;
                Buffer.MemoryCopy(Il2Cpp.Unbox(objects[i]), whole + x, shape.Size, shape.Size);
                x += words;
            }
        }
    }

    static readonly ConcurrentDictionary<nint, (int Index, Il2CppField Has, Il2CppField Value)[]> optional = new();

    // Mono wants a value that may be missing (int?) as an object or nothing, where il2cpp wants the struct.
    public static void BoxOptional(Il2CppMethod method, nint* arguments)
    {
        var all = optional.GetOrAdd(method.Ptr, _ => Enumerable.Range(0, method.ParamCount)
            .Select(i => (i, Type: Il2Cpp.Api.method_get_param(method.Ptr, (uint)i)))
            .Where(p => !Il2Cpp.Api.type_is_byref(p.Type))
            .Select(p => (p.i, Class: new Il2CppClass(Il2Cpp.Api.class_from_type(p.Type))))
            .Where(p => p.Class.Name == "Nullable`1")
            .Select(p => (p.i, p.Class.Field(p.Class.HasField("hasValue") ? "hasValue" : "has_value"), p.Class.Field("value"))).ToArray());
        const int header = 16;   // an object's, which field offsets count and a bare struct doesn't have
        foreach ((int i, Il2CppField has, Il2CppField value) in all)
        {
            byte* at = (byte*)arguments[i];
            uint align;
            arguments[i] = at[(int)has.Offset - header] == 0 ? 0 : Box(value.Class, at + (int)value.Offset - header, Il2Cpp.Api.class_value_size(value.Class.Ptr, &align));
        }
    }

    // Puts a number or struct in a new game object.
    public static nint Box(Il2CppClass type, void* value, int size)
    {
        nint box = type.New();
        Buffer.MemoryCopy(value, Il2Cpp.Unbox(box), size, size);
        return box;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    static int Before(int id, nint arguments, nint result)
    {
        try
        {
            HookedMethod method;
            lock (hooked) method = hooked[id];
            return method.Before(arguments, result) ? 1 : 0;
        }
        catch (Exception e)
        {
            Log.Error("in a hook", e);
            return 0;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    static void After(int id, nint arguments, nint result, int skipped)
    {
        try
        {
            HookedMethod method;
            lock (hooked) method = hooked[id];
            method.After(arguments, result, skipped != 0);
        }
        catch (Exception e)
        {
            Log.Error("in a hook", e);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    static void Raised(long id, nint arguments, nint result)
    {
        try
        {
            events[id](arguments, result);
        }
        catch (Exception e)
        {
            Log.Error("in a game event", e);
        }
    }
}
