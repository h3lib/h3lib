using SharedRuntime;

public sealed class ModB : ISharedMod
{
    public void Load() => Shared.Say($"ModB is number {Shared.Join("ModB")}; together: {Shared.Mods}");
}
