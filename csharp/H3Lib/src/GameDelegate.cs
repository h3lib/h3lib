using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityAction = H3Game.UnityEngine.Events.UnityAction;

namespace H3Lib;

// Turns a C# Action into a delegate the game can call, for events such as Button.onClick.
//
//   button.onClick!.AddListener(GameDelegate.UnityAction(button, () => Log.Info("clicked")));
//
// A game delegate is a target object and a MethodInfo. We give it a copy of the MethodInfo of a game
// method with the same signature (no parameters, returns nothing) whose code pointer is ours; the
// copy's address tells us which Action to run. An exception in the Action is logged, not passed on.
public static unsafe class GameDelegate
{
    const int MethodInfoSize = 88;   // il2cpp's MethodInfo in Unity 6

    static readonly Dictionary<nint, Action> actions = new();

    // target: any live game object that lives as long as the delegate is used, such as the button.
    // The Action is kept for the rest of the game.
    public static UnityAction UnityAction(nint target, Action action)
    {
        if (target == 0) throw new ArgumentException("GameDelegate needs a target object");
        Il2CppMethod model = H3Game.UnityEngine.UI.Button.Methods.Press;
        nint* method = (nint*)NativeMemory.AllocZeroed(MethodInfoSize);
        Buffer.MemoryCopy((void*)model.Ptr, method, MethodInfoSize, MethodInfoSize);
        method[0] = method[1] = (nint)(delegate* unmanaged<nint, nint, void>)&Run;
        actions[(nint)method] = action;

        Il2CppClass type = H3Game.UnityEngine.Events.UnityAction.GameClass;
        nint made = type.New();
        nint info = (nint)method;
        type.Method(".ctor", "System.Object", "System.IntPtr").Invoke(made, target, Arg.Of(&info));
        return new UnityAction(made);
    }

    [UnmanagedCallersOnly]
    static void Run(nint target, nint method)
    {
        try
        {
            if (actions.TryGetValue(method, out Action? action)) action();
            else Log.Error($"game delegate 0x{method:x} has no action");
        }
        catch (Exception e)
        {
            Log.Error("in a game event", e);
        }
    }
}
