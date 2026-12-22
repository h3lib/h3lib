using System;
using System.Collections;
using System.Collections.Generic;

namespace H3Lib;

// The game's arrays and lists, with typed items. The wrappers give you these:
//
//   foreach (Transform? t in bay.TargetPositions!) ...
//   GameObject? first = spawner.Things![0];
//   list.Add(thing);
//
// They are the game's own array or list, not a copy: changing an item changes it for the game. Like all
// wrappers they don't keep it alive (see GcHandle). LINQ works. A game list may change while you go
// through it; take .ToList() first if your code can cause that.

// An array (T[]). Its length can't change: put a longer one in its place, see Resized.
public sealed unsafe class GameArray<T> : Il2CppObject, IReadOnlyList<T>
{
    readonly GameItem<T> _item;

    GameArray(nint ptr, GameItem<T> item) : base(ptr) => _item = item;

    // From a pointer: GameArray<int>.From(p, GameItem.Value<int>()), null for 0.
    public static GameArray<T>? From(nint p, GameItem<T> item) => p == 0 ? null : new GameArray<T>(p, item);

    public int Length => (int)Il2Cpp.ArrayLength(Ptr);
    public int Count => Length;

    public T this[int index]
    {
        get => _item.Read(At(index));
        set => _item.Store(Ptr, At(index), value);
    }

    nint At(int index)
    {
        if ((uint)index >= (uint)Length) throw new ArgumentOutOfRangeException(nameof(index), $"{index}, but the array has {Length} items");
        return Ptr + 32 + (nint)index * _item.Size;
    }

    // A new array of the same kind with the same items, cut off or with empty ones at the end.
    public GameArray<T> Resized(int length)
    {
        nint made = Il2Cpp.Api.array_new(Il2Cpp.Api.class_get_element_class(Class.Ptr), (nuint)length);
        var array = new GameArray<T>(made, _item);
        for (int i = 0; i < Math.Min(length, Length); i++) array[i] = this[i];
        return array;
    }

    public IEnumerator<T> GetEnumerator()
    {
        for (int i = 0; i < Length; i++) yield return this[i];
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

// New arrays from C# values. Nothing keeps a new one alive until the game has it: hand it over right
// away, or hold a GcHandle.
public static unsafe class GameArray
{
    // GameArray.Of<Color32>(Il2CppClass.Find("UnityEngine", "Color32"), pixels)
    public static GameArray<T> Of<T>(Il2CppClass itemClass, ReadOnlySpan<T> values) where T : unmanaged
    {
        int size = Il2Cpp.Api.class_value_size(itemClass.Ptr, null);
        if (size != sizeof(T)) throw new ArgumentException($"a {itemClass} is {size} bytes, {typeof(T).Name} is {sizeof(T)}");
        GameArray<T> array = New(itemClass, values.Length, GameItem.Struct<T>());
        for (int i = 0; i < values.Length; i++) array[i] = values[i];
        return array;
    }

    // GameArray.Of(Transform.GameClass, Transform.From, transforms)
    public static GameArray<T?> Of<T>(Il2CppClass itemClass, Func<nint, T?> from, IReadOnlyList<T?> objects) where T : Il2CppObject
    {
        GameArray<T?> array = New(itemClass, objects.Count, GameItem.Object(from));
        for (int i = 0; i < objects.Count; i++) array[i] = objects[i];
        return array;
    }

    public static GameArray<string?> Strings(IReadOnlyList<string> strings) => GameArray<string?>.From(Il2Cpp.StringArray(strings), GameItem.String)!;

    static GameArray<T> New<T>(Il2CppClass itemClass, int length, GameItem<T> item) =>
        GameArray<T>.From(Il2Cpp.Api.array_new(itemClass.Ptr, (nuint)length), item)!;
}

// A List<T>. Adding and removing call the list's own methods.
public sealed unsafe class GameList<T> : Il2CppObject, IReadOnlyList<T>
{
    // In every List<T>: the array of items, then how many are in use.
    const int ItemsOffset = 16, SizeOffset = 24;

    readonly GameItem<T> _item;

    GameList(nint ptr, GameItem<T> item) : base(ptr) => _item = item;

    public static GameList<T>? From(nint p, GameItem<T> item) => p == 0 ? null : new GameList<T>(p, item);

    public int Count => *(int*)(Ptr + SizeOffset);

    public T this[int index]
    {
        get => _item.Read(At(index));
        set => _item.Store(*(nint*)(Ptr + ItemsOffset), At(index), value);
    }

    nint At(int index)
    {
        if ((uint)index >= (uint)Count) throw new ArgumentOutOfRangeException(nameof(index), $"{index}, but the list has {Count} items");
        return *(nint*)(Ptr + ItemsOffset) + 32 + (nint)index * _item.Size;
    }

    public void Add(T value)
    {
        byte* room = stackalloc byte[_item.Size];
        nint* args = stackalloc nint[1];
        args[0] = _item.Argument((nint)room, value);
        Method("Add", 1).InvokeRaw(Ptr, args);
    }

    public void Insert(int index, T value)
    {
        byte* room = stackalloc byte[_item.Size];
        nint* args = stackalloc nint[2];
        args[0] = (nint)(&index);
        args[1] = _item.Argument((nint)room, value);
        Method("Insert", 2).InvokeRaw(Ptr, args);
    }

    public void RemoveAt(int index)
    {
        nint* args = stackalloc nint[1];
        args[0] = (nint)(&index);
        Method("RemoveAt", 1).InvokeRaw(Ptr, args);
    }

    public void Clear() => Method("Clear", 0).InvokeRaw(Ptr, null);

    // Looked up on this list's own class: List<int> and List<GameObject> have different methods.
    Il2CppMethod Method(string name, int parameters) => methods.GetOrAdd((Class.Ptr, name, parameters), _ =>
    {
        foreach (Il2CppMethod m in Class.Methods())
            if (m.Name == name && m.ParamCount == parameters) return m;
        throw new MissingMemberException($"{Class.FullName}.{name} not found");
    });

    static readonly System.Collections.Concurrent.ConcurrentDictionary<(nint, string, int), Il2CppMethod> methods = new();

    public IEnumerator<T> GetEnumerator()
    {
        for (int i = 0; i < Count; i++) yield return this[i];
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

// How the items of an array or list are stored. The generated wrappers pick the right one.
public abstract class GameItem<T>
{
    internal abstract int Size { get; }
    internal abstract T Read(nint at);
    // Into a game object (holder), telling the game's garbage collector where needed.
    internal abstract void Store(nint holder, nint at, T value);
    // As an argument for a game method; room has Size bytes.
    internal abstract nint Argument(nint room, T value);
}

public static unsafe class GameItem
{
    // Numbers, enums and structs without objects in them.
    public static GameItem<T> Value<T>() where T : unmanaged => Values<T>.Plain;
    // Structs that have objects (or strings, arrays...) in them.
    public static GameItem<T> Struct<T>() where T : unmanaged => Values<T>.WithObjects;
    // Wrapped classes: GameItem.Object(Transform.From).
    public static GameItem<T?> Object<T>(Func<nint, T?> from) where T : Il2CppObject => new Objects<T>(from);
    public static readonly GameItem<string?> String = new Strings();
    // Objects without a wrapper, as their pointer.
    public static readonly GameItem<nint> Pointer = new Pointers();

    sealed class Values<T>(bool objects) : GameItem<T> where T : unmanaged
    {
        internal static readonly Values<T> Plain = new(false), WithObjects = new(true);

        internal override int Size => sizeof(T);
        internal override T Read(nint at) => *(T*)at;

        internal override void Store(nint holder, nint at, T value)
        {
            if (!objects)
            {
                *(T*)at = value;
                return;
            }
            // Any part may be an object, and for the other parts the extra call does no harm.
            for (int i = 0; i < sizeof(T) / sizeof(nint); i++)
                Il2Cpp.Api.gc_wbarrier_set_field(holder, (nint*)at + i, ((nint*)&value)[i]);
            for (int i = sizeof(T) & ~7; i < sizeof(T); i++) ((byte*)at)[i] = ((byte*)&value)[i];
        }

        internal override nint Argument(nint room, T value)
        {
            *(T*)room = value;
            return room;
        }
    }

    abstract class Pointed<T> : GameItem<T>
    {
        protected abstract nint ToGame(T value);
        internal override int Size => sizeof(nint);
        internal override void Store(nint holder, nint at, T value) => Il2Cpp.Api.gc_wbarrier_set_field(holder, (nint*)at, ToGame(value));
        internal override nint Argument(nint room, T value) => ToGame(value);
    }

    sealed class Objects<T>(Func<nint, T?> from) : Pointed<T?> where T : Il2CppObject
    {
        internal override T? Read(nint at) => from(*(nint*)at);
        protected override nint ToGame(T? value) => value;
    }

    sealed class Strings : Pointed<string?>
    {
        internal override string? Read(nint at) => Il2Cpp.ToManaged(*(nint*)at);
        protected override nint ToGame(string? value) => value == null ? 0 : Il2Cpp.String(value);
    }

    sealed class Pointers : Pointed<nint>
    {
        internal override nint Read(nint at) => *(nint*)at;
        protected override nint ToGame(nint value) => value;
    }
}
