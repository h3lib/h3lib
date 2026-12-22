namespace H3Lib;

// Behind the generated X.I of the game's managers (Player.I, Input.I, Items.I, ...): the one object of
// that class, null while there is none. On Unity's thread only.
public static class GameSingleton<T> where T : Il2CppObject, IWrapper<T>
{
    static Il2CppMethod getter;

    public static T? Get()
    {
        if (getter.IsNull)
        {
            // It is in the game's Singleton<T>, one or more classes up.
            Il2CppClass c = T.GameClass;
            while (!c.IsNull && c.Name != "Singleton`1") c = c.Parent;
            if (c.IsNull) throw new System.MissingMemberException($"{T.GameClass} is no Singleton in this version of the game");
            getter = c.Method("get_I");
        }
        return T.From(getter.Invoke(0));
    }
}
