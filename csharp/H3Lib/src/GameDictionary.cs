using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

namespace H3Lib;

// The game's dictionaries and sets, with typed items, like GameArray and GameList:
//
//   foreach ((string name, int count) in thing.Counts!) ...
//   if (thing.Counts!.TryGetValue("shells", out int shells)) ...
//   thing.Counts["shells"] = 5;
//
// Looking up and changing call the game's own methods. Going through one while your code changes it
// gives no error but may skip items; take .ToList() first.

// A Dictionary<K, V>.
public sealed unsafe class GameDictionary<K, V> : Il2CppObject, IReadOnlyDictionary<K, V>
{
    readonly GameItem<K> _key;
    readonly GameItem<V> _value;
    readonly HashTable _table;

    GameDictionary(nint ptr, GameItem<K> key, GameItem<V> value) : base(ptr)
    {
        _key = key;
        _value = value;
        _table = HashTable.Of(Class);
    }

    public static GameDictionary<K, V>? From(nint p, GameItem<K> key, GameItem<V> value) => p == 0 ? null : new GameDictionary<K, V>(p, key, value);

    public int Count => _table.Count(Ptr);

    // Reading a key that isn't there throws; see TryGetValue.
    public V this[K key]
    {
        get => TryGetValue(key, out V? value) ? value : throw new KeyNotFoundException($"no {key} in the game's dictionary");
        set
        {
            byte* keyRoom = stackalloc byte[_key.Size], valueRoom = stackalloc byte[_value.Size];
            nint* args = stackalloc nint[2];
            args[0] = _key.Argument((nint)keyRoom, key);
            args[1] = _value.Argument((nint)valueRoom, value);
            _table.Method("set_Item", 2).InvokeRaw(Ptr, args);
        }
    }

    public bool TryGetValue(K key, [MaybeNullWhen(false)] out V value)
    {
        byte* keyRoom = stackalloc byte[_key.Size], valueRoom = stackalloc byte[_value.Size];
        new Span<byte>(valueRoom, _value.Size).Clear();
        nint* args = stackalloc nint[2];
        args[0] = _key.Argument((nint)keyRoom, key);
        args[1] = (nint)valueRoom;
        bool found = Il2Cpp.Unbox<bool>(_table.Method("TryGetValue", 2).InvokeRaw(Ptr, args));
        value = found ? _value.Read((nint)valueRoom) : default;
        return found;
    }

    public bool ContainsKey(K key) => _table.Ask(Ptr, "ContainsKey", _key, key);
    public bool Remove(K key) => _table.Ask(Ptr, "Remove", _key, key);
    public void Clear() => _table.Method("Clear", 0).InvokeRaw(Ptr, null);

    public IEnumerable<K> Keys => this.Select(pair => pair.Key);
    public IEnumerable<V> Values => this.Select(pair => pair.Value);

    public IEnumerator<KeyValuePair<K, V>> GetEnumerator()
    {
        for (int i = 0; i < _table.Used(Ptr); i++)
        {
            nint entry = _table.Entry(Ptr, i);
            if (entry != 0) yield return new(_key.Read(entry + _table.KeyOffset), _value.Read(entry + _table.ValueOffset));
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

// A HashSet<T>.
public sealed unsafe class GameSet<T> : Il2CppObject, IReadOnlyCollection<T>
{
    readonly GameItem<T> _item;
    readonly HashTable _table;

    GameSet(nint ptr, GameItem<T> item) : base(ptr)
    {
        _item = item;
        _table = HashTable.Of(Class);
    }

    public static GameSet<T>? From(nint p, GameItem<T> item) => p == 0 ? null : new GameSet<T>(p, item);

    public int Count => _table.Count(Ptr);
    public bool Contains(T item) => _table.Ask(Ptr, "Contains", _item, item);
    // False if it was there already.
    public bool Add(T item) => _table.Ask(Ptr, "Add", _item, item);
    public bool Remove(T item) => _table.Ask(Ptr, "Remove", _item, item);
    public void Clear() => _table.Method("Clear", 0).InvokeRaw(Ptr, null);

    public IEnumerator<T> GetEnumerator()
    {
        for (int i = 0; i < _table.Used(Ptr); i++)
        {
            nint entry = _table.Entry(Ptr, i);
            if (entry != 0) yield return _item.Read(entry + _table.ValueOffset);
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

// Where a Dictionary or HashSet class keeps things. Both have an array of entries, in which removed ones
// stay behind, marked. How they are marked and what the fields are called differs between .NET versions,
// so everything is looked up.
sealed unsafe class HashTable
{
    static readonly ConcurrentDictionary<nint, HashTable> known = new();

    public static HashTable Of(Il2CppClass type) => known.GetOrAdd(type.Ptr, _ => new HashTable(type));

    readonly Il2CppClass _type;
    readonly ConcurrentDictionary<(string, int), Il2CppMethod> _methods = new();
    readonly int _entries, _used, _live = -1, _free = -1, _entrySize, _hash, _next;
    readonly bool _hashMarksRemoved;

    public int KeyOffset { get; } = -1;
    public int ValueOffset { get; }

    HashTable(Il2CppClass type)
    {
        _type = type;
        Dictionary<string, Il2CppField> fields = Fields(type);
        Il2CppField entries = fields.TryGetValue("entries", out Il2CppField e) ? e : fields["slots"];
        _entries = (int)entries.Offset;
        if (fields.TryGetValue("lastindex", out Il2CppField last))
        {
            _used = (int)last.Offset;
            _live = (int)fields["count"].Offset;
        }
        else
        {
            _used = (int)fields["count"].Offset;
            _free = (int)fields["freecount"].Offset;
        }

        var entry = new Il2CppClass(Il2Cpp.Api.class_get_element_class(entries.Class.Ptr));
        Dictionary<string, Il2CppField> parts = Fields(entry);
        const int header = 16;   // field offsets count it, but entries in an array have none
        _entrySize = Il2Cpp.Api.class_value_size(entry.Ptr, null);
        _hash = (int)parts["hashcode"].Offset - header;
        _next = (int)parts["next"].Offset - header;
        ValueOffset = (int)parts["value"].Offset - header;
        bool dictionary = parts.TryGetValue("key", out Il2CppField key);
        if (dictionary) KeyOffset = (int)key.Offset - header;
        _hashMarksRemoved = parts["hashcode"].Class.Name == "Int32" && (dictionary || _live >= 0);
    }

    // By name in small letters without the underscore.
    static Dictionary<string, Il2CppField> Fields(Il2CppClass type)
    {
        var fields = new Dictionary<string, Il2CppField>();
        nint iter = 0, f;
        while ((f = Il2Cpp.Api.class_get_fields(type.Ptr, &iter)) != 0)
            fields[Il2Cpp.Str(Il2Cpp.Api.field_get_name(f))!.TrimStart('_').ToLowerInvariant()] = new Il2CppField(f);
        return fields;
    }

    public int Used(nint table) => *(nint*)(table + _entries) == 0 ? 0 : *(int*)(table + _used);
    public int Count(nint table) => _live >= 0 ? *(int*)(table + _live) : *(int*)(table + _used) - *(int*)(table + _free);

    // 0 for a removed one.
    public nint Entry(nint table, int index)
    {
        nint entry = *(nint*)(table + _entries) + 32 + (nint)index * _entrySize;
        bool removed = _hashMarksRemoved ? *(int*)(entry + _hash) < 0 : *(int*)(entry + _next) < -1;
        return removed ? 0 : entry;
    }

    public Il2CppMethod Method(string name, int parameters) => _methods.GetOrAdd((name, parameters), _ =>
    {
        foreach (Il2CppMethod m in _type.Methods())
            if (m.Name == name && m.ParamCount == parameters) return m;
        throw new MissingMemberException($"{_type.FullName}.{name} not found");
    });

    // Calls a method that takes one item and answers yes or no.
    public bool Ask<T>(nint table, string method, GameItem<T> kind, T item)
    {
        byte* room = stackalloc byte[kind.Size];
        nint* args = stackalloc nint[1];
        args[0] = kind.Argument((nint)room, item);
        return Il2Cpp.Unbox<bool>(Method(method, 1).InvokeRaw(table, args));
    }
}
