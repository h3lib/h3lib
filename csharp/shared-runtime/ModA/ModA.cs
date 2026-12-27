using SharedRuntime;

public sealed class ModA : ISharedMod
{
    public void Load()
    {
        Shared.Joined += name => Shared.Say($"ModA hears that {name} joined");
        Shared.Say($"ModA is number {Shared.Join("ModA")}");
    }
}
