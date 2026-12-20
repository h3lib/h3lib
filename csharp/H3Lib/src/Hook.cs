using System;

namespace H3Lib;

// Hooks a game method by swapping its code pointer in the MethodInfo (methodPointer, and
// virtualMethodPointer when it was the same). Calls the game makes through il2cpp (Unity messages
// like Start and Update, runtime_invoke, virtual calls) then go to your function.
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
//   origStart = (delegate* unmanaged<nint, nint, void>)Hook.Install(VendOS.StartMethod,
//                   (delegate* unmanaged<nint, nint, void>)&StartHook);
//
// The hook's signature is the method's as compiled: self first (instance methods), then the
// parameters (objects as nint, value types as themselves), then the MethodInfo* as the last nint.
// An exception escaping an [UnmanagedCallersOnly] method kills the game, so catch everything.
public static unsafe class Hook
{
    // Installs the hook and returns the code pointer it replaced: cast it to your function pointer
    // type and call it to run the original (and any hooks installed before yours).
    public static nint Install(Il2CppMethod method, void* replacement)
    {
        if (method.IsNull) throw new ArgumentException("Hook.Install: null method");
        if (replacement == null) throw new ArgumentException("Hook.Install: null replacement");
        nint* mi = (nint*)method.Ptr;
        nint orig = mi[0];
        if (mi[1] == orig) mi[1] = (nint)replacement;
        mi[0] = (nint)replacement;
        return orig;
    }
}
