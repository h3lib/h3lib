# Sosigs

Spawn them, change them and know when they die.

## Spawn one

In `OnLoad`:

```csharp
WristMenu.Button("Spawn a Sosig", () =>
{
    if (GameSosigs.Find("Greydog") is not { } who) return;
    Vector3 there = GamePlayer.Position + GamePlayer.Facing * 3;
    GameSosigs.Spawn(who, there, AIManager_Team.Hostile, facing: GamePlayer.Facing * -1);
});
```

- `Greydog` is which kind.
- `* 3` is three metres in front of the player.
- `Hostile` shoots at the player. `Friendly` helps.

## Which kinds are there?

Write them to the log:

```csharp
GameLoop.WhenPlayerAppears(_ =>
{
    foreach (SosigProfile who in GameSosigs.Profiles) Log.Info(who.DisplayName ?? "no name");
});
```

## Count kills

```csharp
int dead = 0;
GameSosigs.WhenDies(sosig => GameMessage.Show("Sosig down", $"That makes {++dead}."));
```

This counts every Sosig that dies. Also those the player had nothing to do with.

## Do something with each new one

```csharp
GameSosigs.WhenAppears(sosig => Log.Info("a new Sosig"));
```

## All that are here now

```csharp
WristMenu.Button("Hurt them all", () =>
{
    foreach (Sosig sosig in GameSosigs.All.ToList()) GameWorld.Hurt(sosig, 1000);
});
```

## Make them faster

```csharp
GameLoop.Run(() => Sosig.ListenModifySpeedGlobal(speed => speed.Value *= 1.5f));
```

## Check it worked

1. Go to a place in the sandbox. The hub is not made for fights.
2. Press **Spawn a Sosig**.

## If it did not work

| You see | Do this |
|---|---|
| Nothing appears | There is no such name. List them as above |
| It stands still | It needs a floor it can walk on. Try another place |

## Next

[Controller buttons](controller-buttons.md)
