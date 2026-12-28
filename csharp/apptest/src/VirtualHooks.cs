using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using H3Lib;
using App = H3Game.Footlong.VendOS.App;
using VendOS = H3Game.Footlong.VendOS.VendOS;
using UnityEngine = H3Game.UnityEngine;

namespace AppTest;

// Do hooks catch the game's own virtual calls? VendOS calls App.Opened and App.Closed on whatever app
// it switches between. One hook is installed before the class is used and one after.
static unsafe class VirtualHooks
{
    static delegate* unmanaged<nint, nint, void> opened, closed;
    static readonly List<string> calls = [];
    static nint told;   // the method Opened was called for

    [UnmanagedCallersOnly]
    static void Opened(nint self, nint m) { told = m; calls.Add("opened " + Il2Cpp.ClassOf(self).Name); opened(self, m); }

    [UnmanagedCallersOnly]
    static void Closed(nint self, nint m) { calls.Add("closed " + Il2Cpp.ClassOf(self).Name); closed(self, m); }

    public static void InstallEarly()
    {
        if (Pc.Is) Hook.Before(App.GameClass.Method("Closed"), (App app) => calls.Add("closed " + app.Class.Name));
        else Hook.Install(App.GameClass.Method("Closed"), (delegate* unmanaged<nint, nint, void>)&Closed, o => closed = (delegate* unmanaged<nint, nint, void>)o);
    }

    public static void Run(VendOS os, App ours, Action<string, bool> check)
    {
        Il2CppMethod method = App.GameClass.Method("Opened");
        bool live = true;
        if (Pc.Is) Hook.Before(method, (App app) => calls.Add("opened " + app.Class.Name));
        else Hook.Install(method, (delegate* unmanaged<nint, nint, void>)&Opened, o =>
        {
            opened = (delegate* unmanaged<nint, nint, void>)o;
            live = *(nint*)method.Ptr != o;
        });
        if (!Pc.Is) check("the original is stored before the hook is live", !live);
        if (!Pc.Is) check("then the hook is live", *(nint*)method.Ptr == (nint)(delegate* unmanaged<nint, nint, void>)&Opened);
        HookListener above = Hook.Before(method, (App app) => calls.Add("above"));   // so the library calls Opened
        var fivr = new App(os._appContainer!.GetComponentInChildren(H3Game.Footlong.VendOS.FivR.FivR.GameClass.TypeObject, true)!);
        calls.Clear();
        os.NavigateAppState(ours, 0);
        os.NavigateAppState(fivr, 0);   // inherits both methods
        os.NavigateHome();
        Log.Info($"virtual calls: {string.Join(", ", calls)}");
        check("early hook, the class itself", calls.Contains("closed App"));
        check("early hook, a subclass", calls.Contains("closed FivR"));
        check("late hook, the class itself", calls.Contains("opened App"));
        check("late hook, a subclass", calls.Contains("opened FivR"));
        if (!Pc.Is) check($"a hook under one of ours gets the real method: {told:x}, {method.Ptr:x}", calls.Contains("above") && told == method.Ptr);
        above.Stop();
    }
}
