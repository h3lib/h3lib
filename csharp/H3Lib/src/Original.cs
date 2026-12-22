using System;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace H3Lib;

// The game's code behind a hook, called so that an exception in it comes out as an Il2CppException.
// Called directly from a hook, the game's exception would jump over our C# code, which breaks .NET's
// own bookkeeping and can crash the game much later.
static unsafe class Original
{
    const int MethodInfoSize = 88, FlagsOffset = 76, Virtual = 0x40, Invoker = 2;   // il2cpp's MethodInfo in Unity 6

    static readonly ConcurrentDictionary<(nint Method, nint Code), Il2CppMethod> made = new();

    // The method is a copy with other code. The code still gets the real one as its last argument: another
    // mod's hook may know its methods by that. native/original.c swaps it, and reads what follows the copy.
    // code: what Hook.Install gave as the original. The result's InvokeRaw runs that, not the hook.
    public static Il2CppMethod Of(Il2CppMethod method, nint code) => made.GetOrAdd((method.Ptr, code), _ =>
    {
        nint* copy = (nint*)NativeMemory.Alloc(MethodInfoSize + 2 * (nuint)sizeof(nint));
        Buffer.MemoryCopy((void*)method.Ptr, copy, MethodInfoSize, MethodInfoSize);
        copy[0] = copy[1] = code;
        copy[MethodInfoSize / sizeof(nint)] = method.Ptr;
        copy[MethodInfoSize / sizeof(nint) + 1] = copy[Invoker];
        copy[Invoker] = Native.h3lib_invoke_real();
        *(ushort*)((byte*)copy + FlagsOffset) &= unchecked((ushort)~Virtual);
        return new Il2CppMethod((nint)copy);
    });

    // For a method without arguments or result, such as Unity's Start and Update.
    public static void Run(Il2CppMethod method, nint code, nint self)
    {
        try
        {
            Of(method, code).InvokeRaw(self, null);
        }
        catch (Exception e)
        {
            Log.Error("in the game's own code", e);
        }
    }
}
