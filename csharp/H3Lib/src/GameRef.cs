using H3Game.Footlong.Content;

namespace H3Lib;

// Every generated wrapper class can be made from a pointer, also where its type is a type parameter.
public interface IWrapper<T> where T : class
{
    static abstract T? From(nint ptr);
    static abstract Il2CppClass GameClass { get; }
}

// The game's ExternalReference<T>: how it points at items, rounds, scenes and other content by id,
// without loading them.
//
//   ItemDef? item = loadout.Primary.Asset;
//   loadout.Primary = GameRef<ItemDef>.To(other.RefId.RefId);
//
// It is a struct: to change one inside another object, set the whole field.
public unsafe struct GameRef<T> where T : Il2CppObject, IWrapper<T>
{
    // The same without the type; the generic one has the same fields.
    public ExternalReference Plain;

    public static GameRef<T> To(string refId) => new() { Plain = ExternalReference.Create(refId) };

    public string? RefId => Plain.RefId;
    public bool IsEmpty => Plain.IsEmpty;

    // What it points at. The game looks it up the first time.
    public T? Asset
    {
        get
        {
            nint asset = Plain.GetAsset();
            bool right = asset != 0 && (Il2Cpp.Api.class_is_interface(T.GameClass.Ptr) || Il2Cpp.ClassOf(asset).Is(T.GameClass));
            return right ? T.From(asset) : null;
        }
    }

    public static implicit operator ExternalReference(GameRef<T> r) => r.Plain;
    public override string ToString() => IsEmpty ? "(empty)" : RefId ?? "";
}
