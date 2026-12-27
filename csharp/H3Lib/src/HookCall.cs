using System;
using System.Diagnostics.CodeAnalysis;

namespace H3Lib;

// What Hook.Before and Hook.After (see Hook.cs) give you, and what their functions can ask for besides the
// method's own parameters. HookCall and HookArg are only good inside your function: don't keep them.

// Your function on a game method. Keep it if you want to stop listening.
public sealed class HookListener
{
    internal readonly HookedMethod Method;
    internal readonly HookHandler Handler;
    internal readonly bool IsBefore;
    volatile bool _stopped;
    int _failed;

    internal HookListener(HookedMethod method, bool before, HookHandler handler)
    {
        Method = method;
        IsBefore = before;
        Handler = handler;
    }

    // From any thread, also from inside your function.
    public void Stop()
    {
        _stopped = true;
        Method.Remove(this);
    }

    internal unsafe void Run(HookFrame* frame)
    {
        if (_stopped) return;
        try
        {
            Handler(frame);
        }
        catch (Exception e)
        {
            HookedMethod.LogFailure($"in a function {(IsBefore ? "before" : "after")} {Method.Name}", e.ToString(), ref _failed, ModIdentity.Of(e));
        }
    }
}

// The call that is going on. Take one as an extra parameter, after the ones you need:
//
//   Hook.Before(Player.Methods.Update, (Player player, HookCall call) => call.Skip());
public readonly unsafe struct HookCall : IHookPart
{
    readonly HookFrame* _frame;
    HookCall(HookFrame* frame) => _frame = frame;

    // Don't run the game's method. If it gives something back that is 0, false or null then; take a
    // HookCall<T> to choose it. Only for Hook.Before.
    public void Skip() => _frame->Skip();

    // Whether someone skipped the game's method. Your other functions still run then.
    public bool Skipped => _frame->Skipped;

    object IHookPart.Make(HookValues values) => new Part();

    sealed class Part : HookPart<HookCall>
    {
        internal override HookCall Read(HookFrame* frame) => new(frame);
    }
}

// The same for a method that gives back a T.
//
//   Hook.After(Thing.Methods.GetDamage, (Thing thing, HookCall<float> call) => call.Result *= 2);
//   Hook.Before(Thing.Methods.CanFire, (Thing thing, HookCall<bool> call) => call.Skip(true));
public readonly unsafe struct HookCall<[DynamicallyAccessedMembers(HookedMethod.Constructors)] T> : IHookPart
{
    readonly HookFrame* _frame;
    readonly HookValue<T> _result;

    HookCall(HookFrame* frame, HookValue<T> result)
    {
        _frame = frame;
        _result = result;
    }

    // What the method gives back. Set it after the method has run; before, use Skip(result).
    public T Result
    {
        get => _result.Read(_frame);
        set
        {
            if (!_frame->Done && !_frame->Skipped) throw new InvalidOperationException("The method hasn't run yet: use Skip(result), or Hook.After.");
            _result.Write(_frame, value);
        }
    }

    // Don't run the game's method, and give back this instead. Only for Hook.Before.
    public void Skip(T result)
    {
        _frame->Skip();
        _result.Write(_frame, result);
    }

    public bool Skipped => _frame->Skipped;

    object IHookPart.Make(HookValues values) => new Part(values.Result<T>());

    sealed class Part(HookValue<T> result) : HookPart<HookCall<T>>
    {
        internal override HookCall<T> Read(HookFrame* frame) => new(frame, result);
    }
}

// A parameter that you can change before the method runs. Take HookArg<float> where the method takes a float:
//
//   Hook.Before(Thing.Methods.AddRecoil, (Thing thing, HookArg<float> amount) => amount.Value *= 0.5f);
//
// Works for objects and strings too. A ref or out parameter can also be changed after the method.
public readonly unsafe struct HookArg<[DynamicallyAccessedMembers(HookedMethod.Constructors)] T> : IHookPart
{
    readonly HookFrame* _frame;
    readonly HookValue<T> _arg;

    HookArg(HookFrame* frame, HookValue<T> arg)
    {
        _frame = frame;
        _arg = arg;
    }

    public T Value
    {
        get => _arg.Read(_frame);
        set => _arg.Write(_frame, value);
    }

    object IHookPart.Make(HookValues values) => new Part(values.NextArgument<T>());

    sealed class Part(HookValue<T> arg) : HookPart<HookArg<T>>
    {
        internal override HookArg<T> Read(HookFrame* frame) => new(frame, arg);
    }
}
