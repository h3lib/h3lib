using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using H3Game.UnityEngine.Events;
using UI = H3Game.UnityEngine.UI;

namespace H3Lib;

// Turns C# functions into delegates the game can call, for events such as Button.onClick.
//
//   button.onClick!.AddListener(GameDelegate.UnityAction(button, () => Log.Info("clicked")));
//   GameDelegate.Listen<float>(slider.onValueChanged!, slider, v => Log.Info($"{v}"));
//
// target is any live game object that lives as long as the delegate is used, such as the button.
// The C# function is kept for the rest of the game. An exception in it is logged, not passed on.
//
// How: a game delegate is a target object and a MethodInfo. We give it a copy of the MethodInfo of a
// game method with the same signature, whose code pointer is ours; the copy's address tells us which
// C# function to run.
public static unsafe class GameDelegate
{
    const int MethodInfoSize = 88;   // il2cpp's MethodInfo in Unity 6

    static readonly Dictionary<nint, Delegate> functions = new();

    public static UnityAction UnityAction(nint target, Action action) =>
        new(Create(H3Game.UnityEngine.Events.UnityAction.GameClass, target, UI.Button.Methods.Press,
            (delegate* unmanaged<nint, nint, void>)&Run, action));

    // A System.Action, for the game's functions that ask for one, such as NPCDialogBox.AddDialogButton.
    public static nint Action(nint target, Action action) =>
        Create(Il2CppClass.Find("System", "Action"), target, UI.Button.Methods.Press, (delegate* unmanaged<nint, nint, void>)&Run, action);

    // Listens to a UnityEvent<T> (or a class made from one, like SliderEvent). T: bool, int or float.
    public static void Listen<T>(nint unityEvent, nint target, Action<T> action) where T : unmanaged
    {
        if (unityEvent == 0) throw new ArgumentException("Listen: no event");
        Il2CppMethod add = default;
        for (Il2CppClass k = Il2Cpp.ClassOf(unityEvent); add.IsNull && !k.IsNull; k = k.Parent)
            add = k.Methods().FirstOrDefault(m => m.Name == "AddListener" && m.ParamCount == 1);
        if (add.IsNull) throw new ArgumentException($"{Il2Cpp.ClassOf(unityEvent)} has no AddListener with one parameter");

        var type = new Il2CppClass(Il2Cpp.Api.class_from_type(Il2Cpp.Api.method_get_param(add.Ptr, 0)));
        (Il2CppMethod model, nint code) = default(T) switch
        {
            bool => (UI.Toggle.Methods.SetIsOnWithoutNotify, (nint)(delegate* unmanaged<nint, byte, nint, void>)&RunBool),
            int => (UI.Scrollbar.GameClass.Method("set_numberOfSteps", "System.Int32"), (nint)(delegate* unmanaged<nint, int, nint, void>)&RunInt),
            float => (UI.Slider.GameClass.Method("set_minValue", "System.Single"), (nint)(delegate* unmanaged<nint, float, nint, void>)&RunFloat),
            _ => throw new NotSupportedException($"Listen<{typeof(T).Name}>: only bool, int and float"),
        };
        if (!add.ParamTypeName(0).Contains(model.ParamTypeName(0)))
            throw new ArgumentException($"Listen<{typeof(T).Name}> on an event that sends {add.ParamTypeName(0)}");
        add.Invoke(unityEvent, Create(type, target, model, (void*)code, action));
    }

    // A System.Func<float>; type is that class, e.g. from the field it goes in (Il2CppField.Class).
    public static nint FloatFunc(Il2CppClass type, nint target, Func<float> function) =>
        Create(type, target, UI.Slider.GameClass.Method("get_minValue"), (delegate* unmanaged<nint, nint, float>)&RunFloatFunc, function);

    // A delegate that gets two game objects. type is its class and model any game method that takes the same.
    internal static nint TwoObjects(Il2CppClass type, nint target, Il2CppMethod model, Action<nint, nint> action) =>
        Create(type, target, model, (delegate* unmanaged<nint, nint, nint, nint, void>)&RunTwoObjects, action);

    static nint Create(Il2CppClass type, nint target, Il2CppMethod model, void* code, Delegate function)
    {
        if (target == 0) throw new ArgumentException("GameDelegate needs a target object");
        if (MonoLayer.Active) return MonoBridge.MakeDelegate(type, target, (arguments, result) => RunOnMono(function, arguments, result));
        nint* method = (nint*)NativeMemory.AllocZeroed(MethodInfoSize);
        Buffer.MemoryCopy((void*)model.Ptr, method, MethodInfoSize, MethodInfoSize);
        method[0] = method[1] = (nint)code;
        functions[(nint)method] = function;

        nint made = type.New();
        nint info = (nint)method;
        type.Method(".ctor", "System.Object", "System.IntPtr").Invoke(made, target, Arg.Of(&info));
        return made;
    }

    static void RunOnMono(Delegate function, nint arguments, nint result)
    {
        nint* given = Il2Cpp.ArrayData<nint>(arguments);
        switch (function)
        {
            case Action f: f(); break;
            case Action<bool> f: f(Il2Cpp.Unbox<bool>(given[0])); break;
            case Action<int> f: f(Il2Cpp.Unbox<int>(given[0])); break;
            case Action<float> f: f(Il2Cpp.Unbox<float>(given[0])); break;
            case Action<nint, nint> f: f(given[0], given[1]); break;
            case Func<float> f:
                float value = f();
                Il2Cpp.SetArrayItem(result, 0, MonoBridge.Box(Il2CppClass.Find("System", "Single"), &value, 4));
                break;
        }
    }

    static void Guard<F>(nint method, Action<F> call) where F : Delegate
    {
        try
        {
            if (functions.TryGetValue(method, out Delegate? f)) call((F)f);
            else Log.Error($"game delegate 0x{method:x} has no function");
        }
        catch (Exception e)
        {
            Log.Error("in a game event", e);
        }
    }

    [UnmanagedCallersOnly]
    static void Run(nint target, nint method) => Guard<Action>(method, f => f());

    [UnmanagedCallersOnly]
    static void RunBool(nint target, byte value, nint method) => Guard<Action<bool>>(method, f => f(value != 0));

    [UnmanagedCallersOnly]
    static void RunInt(nint target, int value, nint method) => Guard<Action<int>>(method, f => f(value));

    [UnmanagedCallersOnly]
    static void RunFloat(nint target, float value, nint method) => Guard<Action<float>>(method, f => f(value));

    [UnmanagedCallersOnly]
    static void RunTwoObjects(nint target, nint a, nint b, nint method) => Guard<Action<nint, nint>>(method, f => f(a, b));

    [UnmanagedCallersOnly]
    static float RunFloatFunc(nint target, nint method)
    {
        float result = 0;
        Guard<Func<float>>(method, f => result = f());
        return result;
    }
}
