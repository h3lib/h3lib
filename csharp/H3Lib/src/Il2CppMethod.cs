using System;
using System.Text;

namespace H3Lib;

// A game method (MethodInfo*). Find with klass.Method("set_InHubMode", "System.Boolean").
//
// Two ways to call it:
//  - Call / CallVoid / CallStatic / CallStaticVoid jump straight to the compiled code, like the
//    game's own calls. Fast, but a C# exception thrown inside the game method is not caught: it
//    crashes the game. Fine for getters, setters and Unity calls that don't throw.
//    Arguments: objects as nint, value types as themselves (bool, int, float, Vector3...).
//  - Invoke goes through il2cpp_runtime_invoke, which catches game exceptions and rethrows them
//    here as Il2CppException. Slower; use it for game code that may throw.
//
// Both go through the method's current code pointer, so they run any hooks installed on it.
public readonly unsafe struct Il2CppMethod(nint ptr)
{
    public nint Ptr { get; } = ptr;
    public bool IsNull => Ptr == 0;

    // MethodInfo starts with the compiled code pointer (methodPointer), then virtualMethodPointer.
    public nint CodePointer => *(nint*)Ptr;

    public string Name => Il2Cpp.Str(Il2Cpp.Api.method_get_name(Ptr)) ?? "";
    public bool IsGeneric => Il2Cpp.Api.method_is_generic(Ptr);
    public int ParamCount => (int)Il2Cpp.Api.method_get_param_count(Ptr);
    public Il2CppClass DeclaringClass => new(Il2Cpp.Api.method_get_class(Ptr));
    public string ParamTypeName(int i) => Il2Cpp.Str(Il2Cpp.Api.type_get_name(Il2Cpp.Api.method_get_param(Ptr, (uint)i))) ?? "";

    // "Footlong.VendOS.VendOS::set_InHubMode(System.Boolean)"
    public override string ToString()
    {
        if (IsNull) return "(null method)";
        var sb = new StringBuilder();
        sb.Append(DeclaringClass.FullName).Append("::").Append(Name).Append('(');
        for (int i = 0; i < ParamCount; i++)
        {
            if (i > 0) sb.Append(", ");
            sb.Append(ParamTypeName(i));
        }
        return sb.Append(')').ToString();
    }

    // --- direct calls: instance methods (self = the object), the MethodInfo goes last ----------

    public R Call<R>(nint self) where R : unmanaged =>
        ((delegate* unmanaged<nint, nint, R>)CodePointer)(self, Ptr);

    public R Call<A, R>(nint self, A a) where A : unmanaged where R : unmanaged =>
        ((delegate* unmanaged<nint, A, nint, R>)CodePointer)(self, a, Ptr);

    public R Call<A, B, R>(nint self, A a, B b) where A : unmanaged where B : unmanaged where R : unmanaged =>
        ((delegate* unmanaged<nint, A, B, nint, R>)CodePointer)(self, a, b, Ptr);

    public void CallVoid(nint self) =>
        ((delegate* unmanaged<nint, nint, void>)CodePointer)(self, Ptr);

    public void CallVoid<A>(nint self, A a) where A : unmanaged =>
        ((delegate* unmanaged<nint, A, nint, void>)CodePointer)(self, a, Ptr);

    public void CallVoid<A, B>(nint self, A a, B b) where A : unmanaged where B : unmanaged =>
        ((delegate* unmanaged<nint, A, B, nint, void>)CodePointer)(self, a, b, Ptr);

    // --- direct calls: static methods ----------------------------------------------------------

    public R CallStatic<R>() where R : unmanaged =>
        ((delegate* unmanaged<nint, R>)CodePointer)(Ptr);

    public R CallStatic<A, R>(A a) where A : unmanaged where R : unmanaged =>
        ((delegate* unmanaged<A, nint, R>)CodePointer)(a, Ptr);

    public R CallStatic<A, B, R>(A a, B b) where A : unmanaged where B : unmanaged where R : unmanaged =>
        ((delegate* unmanaged<A, B, nint, R>)CodePointer)(a, b, Ptr);

    public void CallStaticVoid<A>(A a) where A : unmanaged =>
        ((delegate* unmanaged<A, nint, void>)CodePointer)(a, Ptr);

    public void CallStaticVoid<A, B>(A a, B b) where A : unmanaged where B : unmanaged =>
        ((delegate* unmanaged<A, B, nint, void>)CodePointer)(a, b, Ptr);

    // The override that obj's class actually runs (virtual and interface methods); itself otherwise.
    // Direct calls and runtime_invoke both run exactly the MethodInfo given, so resolve first.
    public Il2CppMethod ForObject(nint obj)
    {
        if (obj == 0) return this;
        nint m = Il2Cpp.Api.object_get_virtual_method(obj, Ptr);
        return m == 0 ? this : new Il2CppMethod(m);
    }

    // runtime_invoke with arguments already laid out (see Invoke); no allocation. Used by the
    // generated wrappers.
    public nint InvokeRaw(nint self, nint* args)
    {
        nint exc = 0;
        nint result = Il2Cpp.Api.runtime_invoke(Ptr, self, (void**)args, &exc);
        if (exc != 0) throw new Il2CppException($"{Name} threw: {Il2Cpp.FormatException(exc)}", exc);
        return result;
    }

    // --- runtime_invoke -------------------------------------------------------------------------

    // Calls through il2cpp_runtime_invoke. self is 0 for a static method. Each argument is passed
    // the way il2cpp wants it: an object as its pointer, a value type as a POINTER TO the value
    // (Arg.Of(&myVector)). Returns the result as an object: the object itself for reference types,
    // a box for value types (Il2Cpp.Unbox<T>), 0 for void. Game exceptions become Il2CppException.
    public nint Invoke(nint self, params nint[] args)
    {
        if (IsNull) throw new InvalidOperationException("Invoke on a null method");
        if (args.Length != ParamCount)
            throw new ArgumentException($"{this}: given {args.Length} arguments, it takes {ParamCount}");
        nint exc = 0;
        nint result;
        // On the stack, where the game's garbage collector sees them.
        nint* a = stackalloc nint[args.Length];
        for (int i = 0; i < args.Length; i++) a[i] = args[i];
        result = Il2Cpp.Api.runtime_invoke(Ptr, self, (void**)a, &exc);
        if (exc != 0) throw new Il2CppException($"{Name} threw: {Il2Cpp.FormatException(exc)}", exc);
        return result;
    }
}

// Helpers for Il2CppMethod.Invoke arguments.
public static unsafe class Arg
{
    // A value-type argument: pass the address of a local (Arg.Of(&v)); il2cpp copies it.
    public static nint Of<T>(T* value) where T : unmanaged => (nint)value;
}
