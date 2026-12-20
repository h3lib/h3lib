using System;
using H3Lib.Unity;

namespace H3Lib.Game;

// The hub's vending machine: Footlong.Vendo is the machine (its GameObject tree), Footlong.VendOS
// the computer inside it that runs the apps.

public class Vendo(nint ptr) : MonoBehaviour(ptr)
{
    static class M
    {
        public static readonly Il2CppClass Class = Il2CppClass.Find("Footlong", "Vendo");
        public static readonly Il2CppField _vendOS = Class.Field("_vendOS");
    }

    public static new Il2CppClass GameClass => M.Class;
    public static Vendo? From(nint p) => p == 0 ? null : new Vendo(p);

    // Vendo._vendOS. In a copy made with Instantiate, this points at the copy's own VendOS when
    // the VendOS is inside the Vendo's object tree (it is in the hub).
    public VendOS? VendOS => VendOS.From(M._vendOS.GetObject(Ptr));
}

public class VendOS(nint ptr) : MonoBehaviour(ptr)
{
    static class M
    {
        public static readonly Il2CppClass Class = Il2CppClass.Find("Footlong.VendOS", "VendOS");
        public static readonly Il2CppMethod Start = Class.Method("Start");
        public static readonly Il2CppMethod get_InHubMode = Class.Method("get_InHubMode");
        public static readonly Il2CppMethod set_InHubMode = Class.Method("set_InHubMode", "System.Boolean");
        public static readonly Il2CppMethod get_InSandboxMode = Class.Method("get_InSandboxMode");
        public static readonly Il2CppMethod set_InSandboxMode = Class.Method("set_InSandboxMode", "System.Boolean");
        public static readonly Il2CppMethod get_Vendo = Class.Method("get_Vendo");
    }

    public static new Il2CppClass GameClass => M.Class;
    public static VendOS? From(nint p) => p == 0 ? null : new VendOS(p);

    // VendOS.Start(), the Unity message: hook it to run code as each vendo starts.
    // Hook signature: void (nint self, nint method).
    public static Il2CppMethod StartMethod => M.Start;

    // Set by Start from the scene. Sandbox mode is what makes spawning free.
    public bool InHubMode
    {
        get => M.get_InHubMode.Call<bool>(Ptr);
        set => M.set_InHubMode.CallVoid(Ptr, value);
    }

    public bool InSandboxMode
    {
        get => M.get_InSandboxMode.Call<bool>(Ptr);
        set => M.set_InSandboxMode.CallVoid(Ptr, value);
    }

    // The machine this VendOS runs in; already set before Start.
    public Vendo? Vendo => Vendo.From(M.get_Vendo.Call<nint>(Ptr));
}
