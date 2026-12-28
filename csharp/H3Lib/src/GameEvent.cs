using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace H3Lib;

// Listening to the game's own events. The generated wrappers have a Listen method for each:
//
//   player.ListenOnTakeDamage(damage => Log.Info("ouch"));
//   GameListener l = gun.ListenOnGrab(hand => ...);
//   l.Stop();
//
// Your function runs on whatever thread the game raises the event on, nearly always Unity's. An
// exception in it is logged, not passed on. It is kept until Stop, also when the game object is gone,
// so for things that come and go keep the function small or call Stop.
public sealed class GameListener
{
    internal long Id;
    internal GameEvent.Handler? Handler;
    internal Action? Undo;   // for the ones that aren't a game event

    public void Stop()
    {
        Handler = null;
        GameEvent.Forget(this);
        Undo?.Invoke();
    }
}

// How: a game delegate calls its code with its target object first. Ours all share one function, and the
// target is a boxed number that says which listener it is for. The function takes every register that
// arguments can be in, and the listener knows which ones hold its event's.
public static unsafe class GameEvent
{
    public delegate void Handler(ref EventValues values);

    const int MethodInfoSize = 88, FlagsOffset = 76, Virtual = 0x40;   // il2cpp's MethodInfo in Unity 6

    static readonly ConcurrentDictionary<long, GameListener> listeners = new();
    static readonly ConcurrentDictionary<nint, nint> methods = new();   // by delegate class
    static long lastId;

    // owner: the object, or 0 for a static event. name: the event (add_name) or the field with the delegate.
    // signature: what the handler expects, as Signature gives it. A game update can change an event, and reading
    // the wrong types would crash, so then this throws. The generated wrappers pass it.
    public static GameListener Listen(Il2CppClass type, nint owner, string name, Handler handler, string? signature = null)
    {
        var listener = new GameListener { Id = Interlocked.Increment(ref lastId), Handler = handler };
        listeners[listener.Id] = listener;
        try
        {
            Il2CppMethod add = type.Methods().FirstOrDefault(m => m.Name == "add_" + name && m.ParamCount == 1);
            if (!add.IsNull)
            {
                nint added = Il2Cpp.Api.method_get_param(add.Ptr, 0);
                Check(added);
                var kind = new Il2CppClass(Il2Cpp.Api.class_from_type(added));
                add.Invoke(owner, MakeDelegate(kind, listener.Id));
                return listener;
            }
            Il2CppField field = type.Field(name);
            Il2CppMethod listen = AddListener(field.Class);
            if (!listen.IsNull)   // a UnityEvent: an object that keeps the listeners
            {
                nint action = Il2Cpp.Api.method_get_param(listen.Ptr, 0);
                Check(action);
                nint unityEvent = owner == 0 ? field.GetStaticObject() : field.GetObject(owner);
                if (unityEvent == 0) throw new InvalidOperationException($"{type}.{name} isn't there yet");
                listen.Invoke(unityEvent, MakeDelegate(new Il2CppClass(Il2Cpp.Api.class_from_type(action)), listener.Id));
                return listener;
            }
            Check(Il2Cpp.Api.field_get_type(field.Ptr));
            nint made = MakeDelegate(field.Class, listener.Id);
            nint before = owner == 0 ? field.GetStaticObject() : field.GetObject(owner);
            nint both = Il2CppClass.Find("System", "Delegate").Method("Combine", "System.Delegate", "System.Delegate").Invoke(0, before, made);
            if (owner == 0) field.SetStaticObject(both);
            else field.SetObject(owner, both);
            return listener;
        }
        catch
        {
            listener.Stop();
            throw;
        }

        void Check(nint delegateType)
        {
            if (signature != null && Signature(delegateType) is var now && now != signature)
                throw new MissingMemberException($"the event {type}.{name} has changed: it is {now}, and this mod was made for {signature}");
        }
    }

    static Il2CppMethod AddListener(Il2CppClass type)
    {
        for (; !type.IsNull; type = type.Parent)
            if (type.Methods().FirstOrDefault(m => m.Name == "AddListener" && m.ParamCount == 1) is { IsNull: false } found) return found;
        return default;
    }

    // A delegate type and what it is called with: "System.Action<System.Single>", "Footlong.SomeEvent(System.Int32)".
    static string Signature(nint delegateType)
    {
        string name = Il2Cpp.Str(Il2Cpp.Api.type_get_name(delegateType)) ?? "";
        if (name.Contains('<')) return name;   // says it already
        Il2CppMethod invoke = new Il2CppClass(Il2Cpp.Api.class_from_type(delegateType)).Methods().First(m => m.Name == "Invoke");
        return $"{name}({string.Join(", ", Enumerable.Range(0, invoke.ParamCount).Select(invoke.ParamTypeName))})";
    }

    internal static void Forget(GameListener listener) => listeners.TryRemove(listener.Id, out _);

    static nint MakeDelegate(Il2CppClass kind, long id)
    {
        if (MonoLayer.Active)
            return MonoBridge.MakeDelegate(kind, 0, (arguments, _) =>
            {
                if (!listeners.TryGetValue(id, out GameListener? listener)) return;   // stopped
                nint* whole = stackalloc nint[EventValues.Words];
                double* floating = stackalloc double[EventValues.Words];
                MonoBridge.ToRegisters(kind, arguments, whole, floating);
                var values = new EventValues(whole, floating);
                listener.Handler?.Invoke(ref values);
            });
        nint info = methods.GetOrAdd(kind.Ptr, _ => MakeMethod(kind));
        nint target = Il2CppClass.Find("System", "Int64").New();
        *(long*)Il2Cpp.Unbox(target) = id;
        nint made = kind.New();
        kind.Method(".ctor", "System.Object", "System.IntPtr").Invoke(made, target, Arg.Of(&info));
        return made;
    }

    // A copy of the delegate's own Invoke, which has the right parameters, with our code.
    static nint MakeMethod(Il2CppClass kind)
    {
        Il2CppMethod invoke = kind.Methods().First(m => m.Name == "Invoke");
        nint* copy = (nint*)NativeMemory.Alloc(MethodInfoSize);
        Buffer.MemoryCopy((void*)invoke.Ptr, copy, MethodInfoSize, MethodInfoSize);
        copy[0] = copy[1] = (nint)(delegate* unmanaged<nint, nint, nint, nint, nint, nint, nint, nint,
            double, double, double, double, double, double, double, double, void>)&Raised;
        *(ushort*)((byte*)copy + FlagsOffset) &= unchecked((ushort)~Virtual);
        return (nint)copy;
    }

    [UnmanagedCallersOnly]
    static void Raised(nint target, nint x1, nint x2, nint x3, nint x4, nint x5, nint x6, nint x7,
        double d0, double d1, double d2, double d3, double d4, double d5, double d6, double d7)
    {
        try
        {
            if (!listeners.TryGetValue(*(long*)Il2Cpp.Unbox(target), out GameListener? listener)) return;   // stopped
            nint* whole = stackalloc nint[] { x1, x2, x3, x4, x5, x6, x7 };
            double* floating = stackalloc double[] { d0, d1, d2, d3, d4, d5, d6, d7 };
            var values = new EventValues(whole, floating);
            listener.Handler?.Invoke(ref values);
        }
        catch (Exception e)
        {
            Log.Error("in a game event", e);
        }
    }
}

// A value that an event lets you change: sosig.ListenModifySpeed(speed => speed.Value *= 2).
// Only use it inside your function; the value is gone afterwards.
public readonly unsafe struct Changeable<T> where T : unmanaged
{
    readonly T* _at;
    internal Changeable(T* at) => _at = at;
    public ref T Value => ref *_at;
}

// What an event was raised with, read in order. The generator picks the call for each parameter by
// arm64's rules for passing arguments.
public unsafe struct EventValues
{
    internal const int Words = 16;   // more than there are registers, for a game on Mono
    readonly nint* _whole;
    readonly double* _floating;
    int _nextWhole, _nextFloating;

    internal EventValues(nint* whole, double* floating)
    {
        _whole = whole;
        _floating = floating;
    }

    // Objects, whole numbers, enums, bools, and structs up to 16 bytes that aren't all floats.
    public T Whole<T>(GameItem<T> item)
    {
        nint at = (nint)(_whole + _nextWhole);
        _nextWhole += (item.Size + 7) / 8;
        return item.Read(at);
    }

    // Structs over 16 bytes: a pointer to them.
    public T Pointed<T>(GameItem<T> item) => item.Read(_whole[_nextWhole++]);

    // A float, or a struct of up to four of them such as Vector3: one register each.
    public T Floats<T>(GameItem<T> item)
    {
        float* parts = stackalloc float[4];
        for (int i = 0; i < item.Size / 4; i++) parts[i] = *(float*)(_floating + _nextFloating++);
        return item.Read((nint)parts);
    }

    // A value the listener may change.
    public Changeable<T> Changeable<T>() where T : unmanaged => new((T*)_whole[_nextWhole++]);

    public double Double() => _floating[_nextFloating++];
}
