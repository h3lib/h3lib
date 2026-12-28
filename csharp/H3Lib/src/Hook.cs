using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace H3Lib;

// Runs your code when the game calls one of its methods. Take the object it runs on (unless the method is
// static) and as many of its parameters as you need, with their types written out:
//
//   Hook.After(VendOS.Methods.Start, (VendOS os) => Log.Info($"{os.name} started"));
//   HookListener l = Hook.Before(Transform.Methods.SetParent, (Transform child, Transform? parent) => ...);
//   l.Stop();
//
// To change something, take a HookArg<T> for a parameter, or a HookCall after the parameters:
//
//   Hook.Before(Thing.Methods.AddRecoil, (Thing thing, HookArg<float> amount) => amount.Value *= 0.5f);
//   Hook.Before(Thing.Methods.Explode, (Thing thing, HookCall call) => call.Skip());
//   Hook.After(Thing.Methods.GetDamage, (Thing thing, HookCall<float> call) => call.Result *= 2);
//
// Objects come as their wrapper or nint, structs and enums as the generated ones. If a type is wrong, or the
// method can't be hooked, you get an exception that says so and nothing has changed. Several functions on one
// method run in the order they were added. An exception in one is logged, and the rest still runs; one in the
// game's method is logged too, its caller gets 0, false or null, and the functions after it don't run.
// Calling the same method from your function runs your function again, so change arguments with HookArg
// instead. Each call costs a little (a wrapper or two, and a box in the game for a number or struct it gives
// back): fine for things that run each frame, not for a method called thousands of times in one.
//
// Methods of generic classes, and some rare kinds of parameters, only work with Hook.Install below or not
// at all.
//
// What gets caught: hooking swaps the code pointer in the method's MethodInfo (methodPointer, and
// virtualMethodPointer when it was the same). Calls the game makes through il2cpp (Unity messages
// like Start and Update, runtime_invoke, virtual and interface calls) then go to your function.
//
// Virtual calls are caught whenever you install the hook, for the class itself and for subclasses that
// don't override the method; hook an override separately.
//
// It does NOT catch calls compiled code makes directly to the method (a non-virtual C# call inside
// the game, e.g. MainMenu code calling SaveSlotButtonNew.Redraw): those jump straight to the
// original. Hook something Unity calls if you need to see every call.
//
// Hook.Install is the same without the comfort, for when you need the speed: your function is called directly.
// Hooks chain: each mod keeps the pointer it replaced and calls it, so the original still runs once.
//
//   static delegate* unmanaged<nint, nint, void> origStart;
//
//   [UnmanagedCallersOnly]
//   static void StartHook(nint self, nint method)
//   {
//       try { ... } catch (Exception e) { Log.Error("StartHook", e); }   // never let one escape
//       origStart(self, method);
//   }
//
//   Hook.Install(VendOS.Methods.Start, (delegate* unmanaged<nint, nint, void>)&StartHook,
//       o => origStart = (delegate* unmanaged<nint, nint, void>)o);
//
// The hook's signature is the method's as compiled: self first (instance methods), then the
// parameters (objects as nint, value types as themselves), then the MethodInfo* as the last nint.
// An exception escaping an [UnmanagedCallersOnly] method kills the game, so catch everything.
//
// If the game's method throws when you call it like this, its exception jumps over your C# code. .NET doesn't
// know, and the game may crash much later. For a method that can throw use Hook.Before and Hook.After, which
// catch it.
public static unsafe partial class Hook
{
    // Installs the hook. keepOriginal gets the code pointer it replaces, before the hook can run: cast
    // it to your function pointer type and call it to run the original (and any hooks installed before yours).
    public static void Install(Il2CppMethod method, void* replacement, Action<nint> keepOriginal)
    {
        if (method.IsNull) throw new ArgumentException("Hook.Install: null method");
        if (replacement == null) throw new ArgumentException("Hook.Install: null replacement");
        if (MonoLayer.Active) throw new NotSupportedException($"Hook.Install doesn't work in the game on PC ({method}): use Hook.Before or Hook.After");
        nint* mi = (nint*)method.Ptr;
        nint orig = mi[0];
        if (orig == 0) throw new ArgumentException($"Hook.Install: {method} has no compiled code");
        // It would call itself as the original, forever.
        if (orig == (nint)replacement) throw new InvalidOperationException($"Hook.Install: {method} already has this hook");
        keepOriginal(orig);
        // The game's threads must see what keepOriginal wrote before they see the hook.
        Interlocked.MemoryBarrier();
        bool same = mi[1] == orig;   // else it is a value type's method, which virtual calls reach through a stub
        if (same) mi[1] = (nint)replacement;
        mi[0] = (nint)replacement;
        if (same) PatchVirtual(method, (nint)replacement);
    }

    // The same, returning the code pointer it replaced. The game may call your hook before you have
    // stored that, so only use it where the method can't be running yet.
    public static nint Install(Il2CppMethod method, void* replacement)
    {
        nint original = 0;
        Install(method, replacement, o => original = o);
        return original;
    }

    // --- virtual calls ---------------------------------------------------------------------------
    //
    // A virtual call doesn't look at the MethodInfo but at the object's class, which has a table of (code
    // pointer, MethodInfo) filled in when the class is first used. Classes in use already have the old
    // pointer; the others will copy ours. A method that is also an interface's is in the table again for that.

    const int FlagsOffset = 76, SlotOffset = 80;   // in il2cpp's MethodInfo in Unity 6
    const uint Virtual = 0x40;

    static readonly List<nint> loaded = [];
    static int tableOffset, countOffset;   // of the table and its length in Il2CppClass; -1 if not found

    static void PatchVirtual(Il2CppMethod method, nint replacement)
    {
        uint implementation;
        uint flags = Il2Cpp.Api.method_get_flags(method.Ptr, &implementation);
        if ((flags & Virtual) == 0) return;
        if (tableOffset == 0)
        {
            tableOffset = FindTable();
            countOffset = tableOffset < 0 ? -1 : FindCount();
            if (countOffset < 0) Log.Warn("virtual hooks: don't know how long a class's table is, so calls through an interface may be missed");
        }
        if (tableOffset < 0 || *(ushort*)(method.Ptr + FlagsOffset) != (ushort)flags)
        {
            Log.Warn($"{method}: classes that are in use already won't see this hook");
            return;
        }

        nint owner = Il2Cpp.Api.method_get_class(method.Ptr);
        int slot = *(ushort*)(method.Ptr + SlotOffset), patched = 0;
        lock (loaded)
        {
            loaded.Clear();
            Il2Cpp.Api.class_for_each(&Collect, 0);
            foreach (nint k in loaded)
            {
                nint up = k;
                while (up != 0 && up != owner) up = Il2Cpp.Api.class_get_parent(up);
                if (up == 0) continue;
                // A subclass has all of its parent's slots. If it overrides this one, the method differs.
                nint* table = (nint*)(k + tableOffset);
                int first = countOffset < 0 ? slot : 0, end = countOffset < 0 ? slot + 1 : *(ushort*)(k + countOffset);
                bool any = false;
                for (int i = first; i < end; i++)
                {
                    if (table[i * 2 + 1] != method.Ptr) continue;
                    table[i * 2] = replacement;
                    any = true;
                }
                if (any) patched++;
            }
        }
        if (patched > 0) Log.Info($"virtual hook: {patched} of {loaded.Count} loaded classes updated");
    }

    [UnmanagedCallersOnly]
    static void Collect(nint k, nint context) => loaded.Add(k);

    // System.Object's table holds its own virtual methods; look for them in the class. -1 if they aren't there.
    static int FindTable()
    {
        Il2CppClass o = Il2CppClass.Find("System", "Object");
        Il2CppMethod equals = o.Method("Equals", "System.Object"), hash = o.Method("GetHashCode");
        int At(Il2CppMethod m) => *(ushort*)(m.Ptr + SlotOffset) * 16 + 8;
        for (int offset = 0xC0; offset <= 0x180; offset += 8)
            if (*(nint*)(o.Ptr + offset + At(equals)) == equals.Ptr && *(nint*)(o.Ptr + offset + At(hash)) == hash.Ptr) return offset;
        return -1;
    }

    // Shortly before the table are the numbers of methods, properties, fields, events, nested types and table
    // entries, 16 bits each. Look for the ones we can count ourselves, in classes where they differ.
    static int FindCount()
    {
        Il2CppClass o = Il2CppClass.Find("System", "Object");
        Il2CppClass[] classes = [o, Il2CppClass.Find("System", "String"), Il2CppClass.Find("System", "Type")];
        var counts = new (int Methods, int Properties, int Fields)[classes.Length];
        for (int i = 0; i < classes.Length; i++)
        {
            nint k = classes[i].Ptr, iter = 0;
            counts[i].Methods = classes[i].Methods().Count;
            while (Il2Cpp.Api.class_get_properties(k, &iter) != 0) counts[i].Properties++;
            iter = 0;
            while (Il2Cpp.Api.class_get_fields(k, &iter) != 0) counts[i].Fields++;
        }
        int inObject = 0;   // entries: its virtual methods, nothing else
        foreach (Il2CppMethod m in o.Methods())
        {
            uint implementation;
            if ((Il2Cpp.Api.method_get_flags(m.Ptr, &implementation) & Virtual) != 0) inObject++;
        }

        for (int offset = tableOffset - 64; offset <= tableOffset - 12; offset += 2)
        {
            bool fits = *(ushort*)(o.Ptr + offset + 10) == inObject;
            for (int i = 0; i < classes.Length && fits; i++)
            {
                ushort* at = (ushort*)(classes[i].Ptr + offset);
                fits = at[0] == counts[i].Methods && at[1] == counts[i].Properties && at[2] == counts[i].Fields && at[5] >= inObject;
            }
            if (fits) return offset + 10;
        }
        return -1;
    }
}
