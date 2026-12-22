using System;

namespace H3Lib;

// Base of the typed wrappers (H3Game.UnityEngine.Transform, H3Game.Footlong.VendOS, ...): a game
// object pointer plus C# properties and methods that call the game. Wrappers are cheap and made on
// demand; two wrappers of the same object are equal (==). Wrap a pointer with X.From(ptr), which
// gives null for 0.
//
// A wrapper does not keep its object alive (see GcHandle) and does not check that the pointer
// really is that class: wrapping the wrong object calls the wrong code.
public abstract class Il2CppObject(nint ptr) : IEquatable<Il2CppObject>
{
    public nint Ptr { get; } = ptr;

    public Il2CppClass Class => Il2Cpp.ClassOf(Ptr);

    public static implicit operator nint(Il2CppObject? o) => o?.Ptr ?? 0;

    public bool Equals(Il2CppObject? other) => other is not null && other.Ptr == Ptr;
    public override bool Equals(object? obj) => obj is Il2CppObject o && o.Ptr == Ptr;
    public override int GetHashCode() => Ptr.GetHashCode();
    public static bool operator ==(Il2CppObject? a, Il2CppObject? b) => (a?.Ptr ?? 0) == (b?.Ptr ?? 0);
    public static bool operator !=(Il2CppObject? a, Il2CppObject? b) => !(a == b);

    public override string ToString() => $"{Class.FullName}@0x{Ptr:x}";
}
