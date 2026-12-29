# The player and the world

Health, speed, gravity, slow motion and going places.

## The player

```csharp
WristMenu.Button("Heal me", () => GamePlayer.Heal());
WristMenu.Switch("Can't be hurt", false, on => GamePlayer.Invincible = on);
WristMenu.Switch("Run fast", false, on => GamePlayer.SpeedScale = on ? 2 : 1);
```

Know when something happens to them:

```csharp
GamePlayer.WhenHurt(damage => Log.Info($"ouch: {damage.amount}"));
GamePlayer.WhenDies(_ => Log.Info("dead"));
```

| Write | What it is |
|---|---|
| `GamePlayer.Position` | Where they stand |
| `GamePlayer.Facing` | Where they look |
| `GamePlayer.Health` | How healthy they are |
| `GamePlayer.Teleport(position)` | Puts them somewhere else |

> `GiveMoney`, `TakeMoney` and `GiveExperience` change the player's **save**.
> Use them only when the player asks for it. They are not tested yet.

## Gravity and time

```csharp
WristMenu.Switch("Moon", false, on => GameWorld.GravityScale = on ? 0.17f : 1);
WristMenu.Button("Slow motion", () => GameWorld.SlowMotion(0.3f, 5));
```

- `1` is normal gravity.
- `0.3f, 5` means at 30 % speed for 5 seconds.

## What does the player point at?

```csharp
WristMenu.Button("What is that?", () =>
{
    WorldHit? hit = GameWorld.PointingAt(ControllerHand.Right);
    if (hit?.Item is { } item) GameMessage.Show("That is", GameItems.NameOf(item));
    else GameMessage.Show("That is", "nothing I know.");
});
```

`LookingAt()` does the same for the eyes.

## Go to another place

```csharp
WristMenu.Button("To the range", () =>
{
    if (GameWorld.FindScene("Indoor Range") is { } range) GameWorld.LoadScene(range);
});
```

Do something only in the hub:

```csharp
GameLoop.WhenSceneChanges(scene =>
{
    if (scene.Name == "Hub") Log.Info("home");
});
```

All places in your game:

```csharp
GameLoop.WhenPlayerAppears(_ =>
{
    foreach (SceneDef scene in GameContent.All<SceneDef>()) Log.Info(scene.Name ?? "no name");
});
```

## Check it worked

Build, install and try each button on the wrist menu.

## If it did not work

| You see | Do this |
|---|---|
| Gravity is odd after you removed the mod | It isn't saved. Start the game again |
| It stops after going to another place | You did it once at the start. Do it in `WhenPlayerAppears` |

## Next

[Sosigs](sosigs.md)
