using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace H3Lib;

// Hooks a game method by swapping its code pointer in the MethodInfo (methodPointer, and
// virtualMethodPointer when it was the same). Calls the game makes through il2cpp (Unity messages
// like Start and Update, runtime_invoke, virtual calls) then go to your function.
//
// Virtual calls are caught whenever you install the hook, for the class itself and for subclasses that
// don't override the method; hook an override separately.
//
// It does NOT catch calls compiled code makes directly to the method (a non-virtual C# call inside
// the game, e.g. MainMenu code calling SaveSlotButtonNew.Redraw): those jump straight to the
// original. Hook something Unity calls if you need to see every call.
//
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
public static unsafe class Hook
{
    // Installs the hook. keepOriginal gets the code pointer it replaces, before the hook can run: cast
    // it to your function pointer type and call it to run the original (and any hooks installed before yours).
    public static void Install(Il2CppMethod method, void* replacement, Action<nint> keepOriginal)
    {
        if (method.IsNull) throw new ArgumentException("Hook.Install: null method");
        if (replacement == null) throw new ArgumentException("Hook.Install: null replacement");
        nint* mi = (nint*)method.Ptr;
        nint orig = mi[0];
        if (orig == 0) throw new ArgumentException($"Hook.Install: {method} has no compiled code");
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
    // pointer; the others will copy ours.

    const int FlagsOffset = 76, SlotOffset = 80;   // in il2cpp's MethodInfo in Unity 6
    const uint Virtual = 0x40;

    static readonly List<nint> loaded = [];
    static int tableOffset;   // of the table in Il2CppClass

    static void PatchVirtual(Il2CppMethod method, nint replacement)
    {
        uint implementation;
        uint flags = Il2Cpp.Api.method_get_flags(method.Ptr, &implementation);
        if ((flags & Virtual) == 0) return;
        if (tableOffset == 0) tableOffset = FindTable();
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
                nint* entry = (nint*)(k + tableOffset) + slot * 2;
                if (entry[1] != method.Ptr) continue;
                entry[0] = replacement;
                patched++;
            }
        }
        Log.Info($"virtual hook: {patched} of {loaded.Count} loaded classes updated");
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
}
